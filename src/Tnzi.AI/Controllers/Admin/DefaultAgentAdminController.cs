
namespace Tnzi.AI.Controllers.Admin;

/// <summary>
/// Agent 管理控制器
/// 提供 Agent CRUD、运行、版本、A/B 测试、配置校验、健康摘要与工具组目录等 API 端点，所有方法支持重写。
/// </summary>
/// <remarks>
/// 配置校验、健康摘要与工具组目录由内建 agent 引擎（<c>Tnzi.AI.Engine</c>）实现，端点却留在这里：
/// 两个服务可空注入，未加载引擎时这三个端点答 501（<c>AI_ENGINE_NOT_LOADED</c>），URL 不变。
/// 不在引擎里另起同路由模板的默认控制器，是因为控制器替换按路由模板分组：
/// 消费方在 <c>admin/agents</c> 上注册一个独立控制器会把同组的默认控制器整组替换掉，
/// 那时引擎的端点会安静消失，而消费方并没有要求替换它们。
/// </remarks>
[DefaultController]
[Route("admin/agents")]
[ApiAuthorize(PermissionName = "ai.agent.view")]
public class DefaultAgentAdminController : ApiAdminControllerBase
{
    private const string EngineMissing =
        "This capability requires the built-in agent engine (Tnzi.AI.Engine), which this host has not loaded.";

    protected readonly IAgentService AgentService;

    /// <summary>Agent 配置校验服务；<c>null</c> = 未加载 <c>Tnzi.AI.Engine</c>。</summary>
    protected readonly IAgentValidationService? ValidationService;

    /// <summary>工具注册表；<c>null</c> = 未加载 <c>Tnzi.AI.Engine</c>。</summary>
    protected readonly IToolRegistry? ToolRegistry;

    /// <summary>
    /// 初始化 Agent 管理控制器
    /// </summary>
    public DefaultAgentAdminController(
        IAgentService agentService,
        IAgentValidationService? validationService = null,
        IToolRegistry? toolRegistry = null)
    {
        AgentService = Check.NotNull(agentService);
        ValidationService = validationService;
        ToolRegistry = toolRegistry;
    }

    /// <summary>
    /// 创建 Agent
    /// </summary>
    [HttpPost]
    [ApiAuthorize(PermissionName = "ai.agent.create")]
    public virtual async Task<ApiResult<AgentDto>> Create([FromBody] CreateAgentDto input)
    {
        var result = await AgentService.CreateAsync(input);
        return result.ToApiResult();
    }

    /// <summary>
    /// 更新 Agent
    /// </summary>
    [HttpPut("{id:guid}")]
    [ApiAuthorize(PermissionName = "ai.agent.update")]
    public virtual async Task<ApiResult<AgentDto>> Update(Guid id, [FromBody] UpdateAgentDto input)
    {
        var result = await AgentService.UpdateAsync(id, input);
        return result.ToApiResult();
    }

    /// <summary>
    /// 删除 Agent
    /// </summary>
    [HttpDelete("{id:guid}")]
    [ApiAuthorize(PermissionName = "ai.agent.delete")]
    public virtual async Task<ApiResult> Delete(Guid id)
    {
        var result = await AgentService.DeleteAsync(id);
        return result.ToApiResult();
    }

    /// <summary>
    /// 根据 ID 获取 Agent
    /// </summary>
    [HttpGet("{id:guid}")]
    public virtual async Task<ApiResult<AgentDto>> GetById(Guid id)
    {
        var result = await AgentService.GetByIdAsync(id);
        return result.ToApiResult();
    }

    /// <summary>
    /// 获取 Agent 列表
    /// </summary>
    [HttpPost("query")]
    public virtual async Task<ApiResult<IPagedList<AgentDto>>> GetList([FromBody] AgentListQueryDto query)
    {
        var result = await AgentService.GetListAsync(query);
        return result.ToApiResult();
    }

    /// <summary>
    /// 克隆 Agent
    /// </summary>
    [HttpPost("{id:guid}/clone")]
    [ApiAuthorize(PermissionName = "ai.agent.create")]
    public virtual async Task<ApiResult<AgentDto>> Clone(Guid id, [FromQuery] string? name = null)
    {
        var result = await AgentService.CloneAsync(id, name);
        return result.ToApiResult();
    }

    /// <summary>
    /// 运行 Agent
    /// </summary>
    [HttpPost("{id:guid}/run")]
    [ApiAuthorize(PermissionName = "ai.agent.execute")]
    public virtual async Task<ApiResult<AgentResponseDto>> Run(Guid id, [FromBody] RunAgentRequestDto request, CancellationToken cancellationToken = default)
    {
        // 管理员可代理但默认用自身 ID
        var userId = CurrentUser?.Id ?? request.UserId;
        var result = await AgentService.RunAsync(id, request.Message, request.Content, request.ThreadId, userId, cancellationToken);
        return result.ToApiResult();
    }

    /// <summary>
    /// 获取 Agent 版本列表
    /// </summary>
    [HttpPost("{id:guid}/versions/query")]
    public virtual async Task<ApiResult<IPagedList<AgentVersionDto>>> GetVersions(Guid id, [FromBody] AgentVersionQueryDto query)
    {
        var result = await AgentService.GetVersionsAsync(id, query);
        return result.ToApiResult();
    }

    /// <summary>
    /// 获取指定版本详情
    /// </summary>
    [HttpGet("{id:guid}/versions/{version:int}")]
    public virtual async Task<ApiResult<AgentVersionDto>> GetVersion(Guid id, int version)
    {
        var result = await AgentService.GetVersionAsync(id, version);
        return result.ToApiResult();
    }

    /// <summary>
    /// 回滚到指定版本
    /// </summary>
    [HttpPost("{id:guid}/versions/{version:int}/rollback")]
    [ApiAuthorize(PermissionName = "ai.agent.update")]
    public virtual async Task<ApiResult<AgentDto>> RollbackToVersion(Guid id, int version)
    {
        var result = await AgentService.RollbackToVersionAsync(id, version);
        return result.ToApiResult();
    }

    /// <summary>
    /// 配置 A/B 测试
    /// </summary>
    [HttpPost("{id:guid}/ab-test")]
    [ApiAuthorize(PermissionName = "ai.agent.update")]
    public virtual async Task<ApiResult<AgentDto>> ConfigureAbTest(Guid id, [FromBody] ConfigureAbTestDto input)
    {
        var result = await AgentService.ConfigureAbTestAsync(id, input);
        return result.ToApiResult();
    }

    /// <summary>
    /// 停止 A/B 测试
    /// </summary>
    [HttpDelete("{id:guid}/ab-test")]
    [ApiAuthorize(PermissionName = "ai.agent.update")]
    public virtual async Task<ApiResult<AgentDto>> StopAbTest(Guid id)
    {
        var result = await AgentService.StopAbTestAsync(id);
        return result.ToApiResult();
    }

    /// <summary>
    /// 流式运行 Agent（支持 SSE 和 NDJSON 格式）
    /// </summary>
    [HttpPost("{id:guid}/run/stream")]
    [ApiAuthorize(PermissionName = "ai.agent.execute")]
    public virtual async Task RunStreaming(Guid id, [FromBody] RunAgentRequestDto request, CancellationToken cancellationToken = default)
    {
        var userId = CurrentUser?.Id ?? request.UserId;
        var format = StreamingResponseWriter.NegotiateFormat(Request);
        var stream = AgentService.RunStreamingAsync(id, request.Message, request.Content, request.ThreadId, userId, cancellationToken);
        await StreamingResponseWriter.WriteFullStreamAsync(Response, stream, format, cancellationToken);
    }

    /// <summary>
    /// 验证 Agent 配置有效性。未加载内建 agent 引擎时答 501。
    /// </summary>
    [HttpPost("{id:guid}/validate")]
    public virtual async Task<ApiResult<AgentValidationResultDto>> Validate(Guid id)
    {
        if (ValidationService == null)
            return ApiResult<AgentValidationResultDto>.Error(EngineMissing, 501, ErrorCodes.AgentEngineNotLoaded);

        var result = await ValidationService.ValidateAsync(id);
        return result.ToApiResult();
    }

    /// <summary>
    /// 获取所有 Agent 健康摘要。未加载内建 agent 引擎时答 501。
    /// </summary>
    [HttpGet("health")]
    public virtual async Task<ApiResult<AgentHealthSummaryDto>> GetHealth()
    {
        if (ValidationService == null)
            return ApiResult<AgentHealthSummaryDto>.Error(EngineMissing, 501, ErrorCodes.AgentEngineNotLoaded);

        var result = await ValidationService.GetHealthSummaryAsync();
        return result.ToApiResult();
    }

    /// <summary>
    /// 获取可分配的工具组目录（供 Agent 配置的工具组多选选择器）。未加载内建 agent 引擎时答 501。
    /// </summary>
    [HttpGet("tool-groups")]
    public virtual ApiResult<List<ToolGroupDto>> GetToolGroups()
    {
        if (ToolRegistry == null)
            return ApiResult<List<ToolGroupDto>>.Error(EngineMissing, 501, ErrorCodes.AgentEngineNotLoaded);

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
