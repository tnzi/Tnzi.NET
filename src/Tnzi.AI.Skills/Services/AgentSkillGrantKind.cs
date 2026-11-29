namespace Tnzi.AI.Skills.Services;

/// <summary>
/// Skill grants: the skills an agent may use, by slug. Also answers <see cref="IAgentSkillGrants"/> for runtimes that only
/// need the slugs (the external CLI writes the granted skills into its workspace).
/// </summary>
public sealed class AgentSkillGrantKind(
    IRepository<AgentSkillGrant, Guid> grants,
    IOptions<MultiTenancyOptions>? multiTenancyOptions = null,
    ICurrentTenant? currentTenant = null,
    ICurrentUser? currentUser = null)
    : AgentGrantKindBase<AgentSkillGrant>(grants, multiTenancyOptions, currentTenant, currentUser), IAgentSkillGrants
{
    /// <inheritdoc />
    public override GrantResourceType ResourceType => GrantResourceType.Skill;

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> GetSkillSlugsAsync(Guid agentId, CancellationToken ct = default)
        => Ordered(await LoadEnabledAsync([agentId], ct)).Select(g => g.SkillSlug).ToList();

    /// <inheritdoc />
    public override Task ReconcileAsync(Guid agentId, AgentGrantChanges changes, CancellationToken ct = default)
    {
        Check.NotNull(changes);
        return ReconcileKeysAsync(
            agentId, changes.SkillSlugs, g => g.AgentId == agentId, g => g.SkillSlug,
            slug => new AgentSkillGrant { AgentId = agentId, SkillSlug = slug, IsEnabled = true, Priority = 0 },
            StringComparer.Ordinal, ct);
    }

    /// <inheritdoc />
    public override async Task<IReadOnlyList<AgentGrantUsageDto>> GetAgentsUsingAsync(string resourceKey, CancellationToken ct = default)
    {
        Check.NotNullOrWhiteSpace(resourceKey);
        // 经导航投影：Agent 的软删除过滤随 join 生效，已删除 Agent 的遗留 grant 行不会被算作「在用」。
        var rows = await Grants.AsQueryable()
            .Where(g => g.SkillSlug == resourceKey && g.IsEnabled && g.Agent != null)
            .Select(g => new AgentGrantUsageDto { AgentId = g.AgentId, AgentName = g.Agent!.Name, AgentIsEnabled = g.Agent.IsEnabled })
            .ToListAsync(ct);
        return DistinctByAgent(rows);
    }

    /// <inheritdoc />
    protected override AgentGrantsProjection Project(IReadOnlyList<AgentSkillGrant> orderedGrants) => new()
    {
        SkillSlugs = orderedGrants.Select(g => g.SkillSlug).ToList()
    };

    /// <inheritdoc />
    protected override AgentGrantListDto List(IReadOnlyList<AgentSkillGrant> orderedGrants) => new()
    {
        Skills = ToGrantDtos(orderedGrants, g => g.SkillSlug)
    };
}
