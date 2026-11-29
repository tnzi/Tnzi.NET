namespace Tnzi.AI.Engine.Controllers.Admin;

/// <summary>
/// 反向查询属于内建 agent 引擎的两类授权：哪些 Agent 用着某个工具组 / 工具、某个知识库。
/// 与 <c>DefaultAgentGrantAdminController</c> 共用路由前缀 <c>admin/agents/grants</c>；所有方法支持重写。
/// </summary>
[DefaultController]
[Route("admin/agents/grants")]
[ApiAuthorize(PermissionName = "ai.agent.view")]
public class DefaultAgentEngineGrantAdminController : ApiAdminControllerBase
{
    protected readonly IAgentGrantService GrantService;

    public DefaultAgentEngineGrantAdminController(IAgentGrantService grantService)
    {
        GrantService = Check.NotNull(grantService);
    }

    /// <summary>
    /// 反向查询：持有指定工具组/工具键已启用授权的（未删除）Agent，按名称排序。
    /// Non-deleted agents holding an enabled grant for the given tool group/tool key, ordered by name.
    /// </summary>
    [HttpGet("reverse/tool")]
    public virtual async Task<ApiResult<IReadOnlyList<AgentGrantUsageDto>>> ReverseByTool([FromQuery] string key, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(key))
            return ApiResult<IReadOnlyList<AgentGrantUsageDto>>.Error("Query parameter 'key' is required.", 400);

        var agents = await GrantService.GetAgentsUsingToolAsync(key, ct);
        return ApiResult<IReadOnlyList<AgentGrantUsageDto>>.Ok(agents);
    }

    /// <summary>
    /// 反向查询：持有指定知识库已启用授权的（未删除）Agent，按名称排序。
    /// Non-deleted agents holding an enabled grant for the given knowledge base, ordered by name.
    /// </summary>
    [HttpGet("reverse/knowledge")]
    public virtual async Task<ApiResult<IReadOnlyList<AgentGrantUsageDto>>> ReverseByKnowledge([FromQuery] Guid knowledgeBaseId, CancellationToken ct = default)
    {
        var agents = await GrantService.GetAgentsUsingKnowledgeAsync(knowledgeBaseId, ct);
        return ApiResult<IReadOnlyList<AgentGrantUsageDto>>.Ok(agents);
    }
}
