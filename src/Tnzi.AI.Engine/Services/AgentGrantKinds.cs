namespace Tnzi.AI.Engine.Services;

/// <summary>
/// Tool grants: tool groups (<see cref="GrantType.Group"/>) and single tools (<see cref="GrantType.Tool"/>), two lists in
/// one table. Reconciling one list never touches the other.
/// </summary>
public sealed class AgentToolGrantKind(
    IRepository<AgentToolGrant, Guid> grants,
    IOptions<MultiTenancyOptions>? multiTenancyOptions = null,
    ICurrentTenant? currentTenant = null,
    ICurrentUser? currentUser = null)
    : AgentGrantKindBase<AgentToolGrant>(grants, multiTenancyOptions, currentTenant, currentUser)
{
    /// <inheritdoc />
    public override GrantResourceType ResourceType => GrantResourceType.Tool;

    /// <inheritdoc />
    public override async Task ReconcileAsync(Guid agentId, AgentGrantChanges changes, CancellationToken ct = default)
    {
        Check.NotNull(changes);
        await ReconcileKeysAsync(
            agentId, changes.ToolGroups, g => g.AgentId == agentId && g.GrantType == GrantType.Group, g => g.ToolKey,
            key => new AgentToolGrant { AgentId = agentId, GrantType = GrantType.Group, ToolKey = key, IsEnabled = true, Priority = 0 },
            StringComparer.Ordinal, ct);
        await ReconcileKeysAsync(
            agentId, changes.ToolNames, g => g.AgentId == agentId && g.GrantType == GrantType.Tool, g => g.ToolKey,
            key => new AgentToolGrant { AgentId = agentId, GrantType = GrantType.Tool, ToolKey = key, IsEnabled = true, Priority = 0 },
            StringComparer.Ordinal, ct);
    }

    /// <inheritdoc />
    public override async Task<IReadOnlyList<AgentGrantUsageDto>> GetAgentsUsingAsync(string resourceKey, CancellationToken ct = default)
    {
        Check.NotNullOrWhiteSpace(resourceKey);
        // 经导航投影：Agent 的软删除过滤随 join 生效，已删除 Agent 的遗留 grant 行不会被算作「在用」。
        var rows = await Grants.AsQueryable()
            .Where(g => g.ToolKey == resourceKey && g.IsEnabled && g.Agent != null)
            .Select(g => new AgentGrantUsageDto { AgentId = g.AgentId, AgentName = g.Agent!.Name, AgentIsEnabled = g.Agent.IsEnabled })
            .ToListAsync(ct);
        return DistinctByAgent(rows);
    }

    /// <inheritdoc />
    protected override AgentGrantsProjection Project(IReadOnlyList<AgentToolGrant> orderedGrants) => new()
    {
        ToolGroups = orderedGrants.Where(g => g.GrantType == GrantType.Group).Select(g => g.ToolKey).ToList(),
        ToolNames = orderedGrants.Where(g => g.GrantType == GrantType.Tool).Select(g => g.ToolKey).ToList()
    };

    /// <inheritdoc />
    protected override AgentGrantListDto List(IReadOnlyList<AgentToolGrant> orderedGrants) => new()
    {
        ToolGroups = ToGrantDtos(orderedGrants.Where(g => g.GrantType == GrantType.Group), g => g.ToolKey),
        ToolNames = ToGrantDtos(orderedGrants.Where(g => g.GrantType == GrantType.Tool), g => g.ToolKey)
    };
}

/// <summary>Knowledge-base grants.</summary>
public sealed class AgentKnowledgeGrantKind(
    IRepository<AgentKnowledgeGrant, Guid> grants,
    IOptions<MultiTenancyOptions>? multiTenancyOptions = null,
    ICurrentTenant? currentTenant = null,
    ICurrentUser? currentUser = null)
    : AgentGrantKindBase<AgentKnowledgeGrant>(grants, multiTenancyOptions, currentTenant, currentUser)
{
    /// <inheritdoc />
    public override GrantResourceType ResourceType => GrantResourceType.Knowledge;

    /// <inheritdoc />
    public override Task ReconcileAsync(Guid agentId, AgentGrantChanges changes, CancellationToken ct = default)
    {
        Check.NotNull(changes);
        return ReconcileKeysAsync(
            agentId, changes.KnowledgeBaseIds, g => g.AgentId == agentId, g => g.KnowledgeBaseId,
            id => new AgentKnowledgeGrant { AgentId = agentId, KnowledgeBaseId = id, IsEnabled = true, Priority = 0 },
            EqualityComparer<Guid>.Default, ct);
    }

    /// <inheritdoc />
    public override async Task<IReadOnlyList<AgentGrantUsageDto>> GetAgentsUsingAsync(string resourceKey, CancellationToken ct = default)
    {
        if (!Guid.TryParse(resourceKey, out var knowledgeBaseId))
        {
            return [];
        }

        var rows = await Grants.AsQueryable()
            .Where(g => g.KnowledgeBaseId == knowledgeBaseId && g.IsEnabled && g.Agent != null)
            .Select(g => new AgentGrantUsageDto { AgentId = g.AgentId, AgentName = g.Agent!.Name, AgentIsEnabled = g.Agent.IsEnabled })
            .ToListAsync(ct);
        return DistinctByAgent(rows);
    }

    /// <inheritdoc />
    protected override AgentGrantsProjection Project(IReadOnlyList<AgentKnowledgeGrant> orderedGrants) => new()
    {
        KnowledgeBaseIds = orderedGrants.Select(g => g.KnowledgeBaseId).ToList()
    };

    /// <inheritdoc />
    protected override AgentGrantListDto List(IReadOnlyList<AgentKnowledgeGrant> orderedGrants) => new()
    {
        KnowledgeBases = ToGrantDtos(orderedGrants, g => g.KnowledgeBaseId.ToString())
    };
}
