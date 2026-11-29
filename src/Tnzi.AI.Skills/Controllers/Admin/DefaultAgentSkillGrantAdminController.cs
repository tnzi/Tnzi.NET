namespace Tnzi.AI.Skills.Controllers.Admin;

/// <summary>
/// 反向查询技能授权：哪些 Agent 用着某个技能。
/// 与 <c>DefaultAgentGrantAdminController</c> 共用路由前缀 <c>admin/agents/grants</c>；所有方法支持重写。
/// </summary>
[DefaultController]
[Route("admin/agents/grants")]
[ApiAuthorize(PermissionName = "ai.agent.view")]
public class DefaultAgentSkillGrantAdminController : ApiAdminControllerBase
{
    protected readonly IAgentGrantService GrantService;

    public DefaultAgentSkillGrantAdminController(IAgentGrantService grantService)
    {
        GrantService = Check.NotNull(grantService);
    }

    /// <summary>
    /// 反向查询：持有指定技能 slug 已启用授权的（未删除）Agent，按名称排序。
    /// Non-deleted agents holding an enabled grant for the given skill slug, ordered by name.
    /// </summary>
    [HttpGet("reverse/skill")]
    public virtual async Task<ApiResult<IReadOnlyList<AgentGrantUsageDto>>> ReverseBySkill([FromQuery] string slug, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(slug))
            return ApiResult<IReadOnlyList<AgentGrantUsageDto>>.Error("Query parameter 'slug' is required.", 400);

        var agents = await GrantService.GetAgentsUsingSkillAsync(slug, ct);
        return ApiResult<IReadOnlyList<AgentGrantUsageDto>>.Ok(agents);
    }
}
