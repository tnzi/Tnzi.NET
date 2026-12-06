namespace Tnzi.AI.Services;

/// <summary>
/// Agent 授权服务实现 - Agent ↔ 工具/技能/知识库授权的统一入口，按授权类别分派给已注册的 <see cref="IAgentGrantKind"/>。
/// 见 <see cref="IAgentGrantService"/>。
/// </summary>
/// <remarks>
/// <para>
/// 每类授权住在拥有它的那部分框架里：工具与知识库授权随内建 agent 引擎（<c>Tnzi.AI.Engine</c>），
/// 技能授权随 <c>Tnzi.AI.Skills</c>。没加载的那一类没有表，这里也就不查：投影与列表里那一类是空的，
/// 反向查询答空列表，按类别的启停 / 优先级 / 删除答 false（「没有这条授权」）。
/// </para>
/// <para>
/// 只有一种情形不能静默：要给没加载的那一类<b>写入非空列表</b>（建 Agent 或回滚版本时带着工具组，宿主却没有引擎）。
/// 那时答 501 并说出缺哪个模块，而不是吞掉调用方的意图、返回一个看似成功的 Agent。null 与空列表照旧是「不变」与「没有」，不报错。
/// </para>
/// </remarks>
public class AgentGrantService : IAgentGrantService
{
    private readonly IReadOnlyList<IAgentGrantKind> _kinds;

    public AgentGrantService(IEnumerable<IAgentGrantKind> kinds)
    {
        _kinds = Check.NotNull(kinds).ToList();
    }

    // =====================================================================
    // Projection (read)
    // =====================================================================

    public async Task<AgentGrantsProjection> GetGrantsAsync(Guid agentId, CancellationToken ct = default)
    {
        var projections = await GetGrantsAsync([agentId], ct);
        return projections[agentId];
    }

    public async Task<IReadOnlyDictionary<Guid, AgentGrantsProjection>> GetGrantsAsync(
        IReadOnlyList<Guid> agentIds, CancellationToken ct = default)
    {
        Check.NotNull(agentIds);

        var ids = agentIds.Distinct().ToList();
        var result = ids.ToDictionary(id => id, _ => new AgentGrantsProjection());
        if (ids.Count == 0) return result;

        // 每类授权各一次 WHERE AgentId IN (...)，避免逐 Agent 的 N+1；每类只填自己那几个列表，这里逐个并进来。
        foreach (var kind in _kinds)
        {
            var contributed = await kind.GetGrantsAsync(ids, ct);
            foreach (var (agentId, part) in contributed)
            {
                if (result.TryGetValue(agentId, out var current))
                {
                    result[agentId] = Merge(current, part);
                }
            }
        }

        return result;
    }

    public async Task<AgentGrantListDto> ListGrantsAsync(Guid agentId, CancellationToken ct = default)
    {
        var result = new AgentGrantListDto();
        foreach (var kind in _kinds)
        {
            var part = await kind.ListGrantsAsync(agentId, ct);
            result = new AgentGrantListDto
            {
                ToolGroups = [.. result.ToolGroups, .. part.ToolGroups],
                ToolNames = [.. result.ToolNames, .. part.ToolNames],
                Skills = [.. result.Skills, .. part.Skills],
                KnowledgeBases = [.. result.KnowledgeBases, .. part.KnowledgeBases]
            };
        }

        return result;
    }

    /// <summary>两份投影逐列表首尾相接（每类只填自己的列表，正常情况下同一列表只有一方非空）。</summary>
    private static AgentGrantsProjection Merge(AgentGrantsProjection left, AgentGrantsProjection right) => new()
    {
        ToolGroups = [.. left.ToolGroups, .. right.ToolGroups],
        ToolNames = [.. left.ToolNames, .. right.ToolNames],
        SkillSlugs = [.. left.SkillSlugs, .. right.SkillSlugs],
        KnowledgeBaseIds = [.. left.KnowledgeBaseIds, .. right.KnowledgeBaseIds]
    };

    // =====================================================================
    // Reconcile (write) - tri-state PATCH semantics
    // =====================================================================

    public Task ReconcileToolGroupsAsync(Guid agentId, IReadOnlyList<string>? groups, CancellationToken ct = default)
        => ReconcileAsync(GrantResourceType.Tool, groups?.Count ?? 0, agentId, new AgentGrantChanges { ToolGroups = groups }, ct);

    public Task ReconcileToolNamesAsync(Guid agentId, IReadOnlyList<string>? toolNames, CancellationToken ct = default)
        => ReconcileAsync(GrantResourceType.Tool, toolNames?.Count ?? 0, agentId, new AgentGrantChanges { ToolNames = toolNames }, ct);

    public Task ReconcileSkillsAsync(Guid agentId, IReadOnlyList<string>? slugs, CancellationToken ct = default)
        => ReconcileAsync(GrantResourceType.Skill, slugs?.Count ?? 0, agentId, new AgentGrantChanges { SkillSlugs = slugs }, ct);

    public Task ReconcileKnowledgeAsync(Guid agentId, IReadOnlyList<Guid>? knowledgeBaseIds, CancellationToken ct = default)
        => ReconcileAsync(GrantResourceType.Knowledge, knowledgeBaseIds?.Count ?? 0, agentId, new AgentGrantChanges { KnowledgeBaseIds = knowledgeBaseIds }, ct);

    private async Task ReconcileAsync(GrantResourceType type, int desiredCount, Guid agentId, AgentGrantChanges changes, CancellationToken ct)
    {
        var kind = Find(type);
        if (kind == null)
        {
            if (desiredCount > 0)
            {
                throw new BusinessException(
                    $"{type} grants need the {ProvidingModule(type)} module, which this application does not load.",
                    ErrorCodes.AgentGrantKindNotLoaded, 501);
            }

            return;
        }

        await kind.ReconcileAsync(agentId, changes, ct);
    }

    // =====================================================================
    // Per-grant CRUD (governance surface)
    // =====================================================================

    public async Task<bool> SetGrantEnabledAsync(GrantResourceType resourceType, Guid grantId, bool enabled, CancellationToken ct = default)
        => Find(resourceType) is { } kind && await kind.SetGrantEnabledAsync(grantId, enabled, ct);

    public async Task<bool> SetGrantPriorityAsync(GrantResourceType resourceType, Guid grantId, int priority, CancellationToken ct = default)
        => Find(resourceType) is { } kind && await kind.SetGrantPriorityAsync(grantId, priority, ct);

    public async Task<bool> DeleteGrantAsync(GrantResourceType resourceType, Guid grantId, CancellationToken ct = default)
        => Find(resourceType) is { } kind && await kind.DeleteGrantAsync(grantId, ct);

    // =====================================================================
    // Reverse query - "which agents use resource X"
    // =====================================================================

    public Task<IReadOnlyList<AgentGrantUsageDto>> GetAgentsUsingToolAsync(string toolKey, CancellationToken ct = default)
        => AgentsUsingAsync(GrantResourceType.Tool, Check.NotNullOrWhiteSpace(toolKey), ct);

    public Task<IReadOnlyList<AgentGrantUsageDto>> GetAgentsUsingSkillAsync(string skillSlug, CancellationToken ct = default)
        => AgentsUsingAsync(GrantResourceType.Skill, Check.NotNullOrWhiteSpace(skillSlug), ct);

    public Task<IReadOnlyList<AgentGrantUsageDto>> GetAgentsUsingKnowledgeAsync(Guid knowledgeBaseId, CancellationToken ct = default)
        => AgentsUsingAsync(GrantResourceType.Knowledge, knowledgeBaseId.ToString(), ct);

    private async Task<IReadOnlyList<AgentGrantUsageDto>> AgentsUsingAsync(GrantResourceType type, string key, CancellationToken ct)
        => Find(type) is { } kind ? await kind.GetAgentsUsingAsync(key, ct) : [];

    public bool HasKind(GrantResourceType resourceType) => Find(resourceType) != null;

    private IAgentGrantKind? Find(GrantResourceType type) => _kinds.FirstOrDefault(k => k.ResourceType == type);

    private static string ProvidingModule(GrantResourceType type) => type switch
    {
        GrantResourceType.Skill => "Tnzi.AI.Skills",
        _ => "Tnzi.AI.Engine"
    };
}
