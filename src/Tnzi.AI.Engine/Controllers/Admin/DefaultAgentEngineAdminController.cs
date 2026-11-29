namespace Tnzi.AI.Engine.Controllers.Admin;

/// <summary>
/// Agent 管理里属于内建 agent 引擎的端点：配置校验、健康摘要、可分配的工具组目录。
/// 与 Agent 的 CRUD（<see cref="Tnzi.AI.Controllers.Admin.DefaultAgentAdminController"/>）共用路由前缀 <c>admin/agents</c>，只在加载了引擎时存在；
/// 所有方法支持重写。
/// </summary>
[DefaultController]
[Route("admin/agents")]
[ApiAuthorize(PermissionName = "ai.agent.view")]
public class DefaultAgentEngineAdminController : ApiAdminControllerBase
{
    protected readonly IAgentValidationService ValidationService;
    protected readonly IToolRegistry ToolRegistry;

    public DefaultAgentEngineAdminController(IAgentValidationService validationService, IToolRegistry toolRegistry)
    {
        ValidationService = Check.NotNull(validationService);
        ToolRegistry = Check.NotNull(toolRegistry);
    }

    /// <summary>
    /// 验证 Agent 配置有效性
    /// </summary>
    [HttpPost("{id:guid}/validate")]
    public virtual async Task<ApiResult<AgentValidationResultDto>> Validate(Guid id)
    {
        var result = await ValidationService.ValidateAsync(id);
        return result.ToApiResult();
    }

    /// <summary>
    /// 获取所有 Agent 健康摘要
    /// </summary>
    [HttpGet("health")]
    public virtual async Task<ApiResult<AgentHealthSummaryDto>> GetHealth()
    {
        var result = await ValidationService.GetHealthSummaryAsync();
        return result.ToApiResult();
    }

    /// <summary>
    /// 获取可分配的工具组目录（供 Agent 配置的工具组多选选择器，替代自由文本）
    /// </summary>
    [HttpGet("tool-groups")]
    public virtual ApiResult<List<ToolGroupDto>> GetToolGroups()
    {
        var groups = ToolRegistry.GetAllGroupNames()
            .OrderBy(g => g, StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                var tools = ToolRegistry.GetToolsByGroup(g);
                return new ToolGroupDto
                {
                    Name = g,
                    ToolCount = tools.Count,
                    ToolNames = tools.Select(t => t.Name).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList()
                };
            })
            .ToList();
        return ApiResult<List<ToolGroupDto>>.Ok(groups);
    }
}
