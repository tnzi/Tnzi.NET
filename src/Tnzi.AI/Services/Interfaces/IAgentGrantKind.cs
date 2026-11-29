namespace Tnzi.AI.Services;

/// <summary>
/// One kind of agent grant (tools, skills or knowledge bases): its projection, its reconcile, its governance and its
/// reverse query.
/// </summary>
/// <remarks>
/// <see cref="IAgentGrantService"/> is the agent's whole grant surface and dispatches to the registered kinds, so each kind
/// of grant lives with the part of the framework that owns it: tool and knowledge grants with the built-in agent engine,
/// skill grants with <c>Tnzi.AI.Skills</c>. A host that does not load that part has no table for the kind and never queries
/// one. A kind fills only its own lists of the projections and listings it answers, and applies only its own fields of an
/// <see cref="AgentGrantChanges"/>.
/// </remarks>
public interface IAgentGrantKind
{
    /// <summary>The kind of grant this answers for.</summary>
    GrantResourceType ResourceType { get; }

    /// <summary>
    /// The enabled grants of this kind for each of <paramref name="agentIds"/>, as projections that fill only this kind's
    /// lists, ordered by priority (highest first), then by creation time. An agent without any grant of this kind may be left out.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, AgentGrantsProjection>> GetGrantsAsync(IReadOnlyList<Guid> agentIds, CancellationToken ct = default);

    /// <summary>Every grant of this kind on the agent, disabled ones included, in this kind's lists only.</summary>
    Task<AgentGrantListDto> ListGrantsAsync(Guid agentId, CancellationToken ct = default);

    /// <summary>Applies this kind's fields of <paramref name="changes"/> with the tri-state semantics of <see cref="IAgentGrantService"/>.</summary>
    Task ReconcileAsync(Guid agentId, AgentGrantChanges changes, CancellationToken ct = default);

    /// <summary>Enables or disables one grant of this kind. False when there is no such grant.</summary>
    Task<bool> SetGrantEnabledAsync(Guid grantId, bool enabled, CancellationToken ct = default);

    /// <summary>Sets the priority of one grant of this kind. False when there is no such grant.</summary>
    Task<bool> SetGrantPriorityAsync(Guid grantId, int priority, CancellationToken ct = default);

    /// <summary>Deletes one grant of this kind. False when there is no such grant.</summary>
    Task<bool> DeleteGrantAsync(Guid grantId, CancellationToken ct = default);

    /// <summary>The agents with an enabled grant of this kind on <paramref name="resourceKey"/>, ordered by agent name.</summary>
    Task<IReadOnlyList<AgentGrantUsageDto>> GetAgentsUsingAsync(string resourceKey, CancellationToken ct = default);
}

/// <summary>
/// The grant lists to set on an agent. A null list leaves that list as it is; a list (empty included) is the set of grants
/// that should be enabled. See <see cref="IAgentGrantService"/> for what happens to disabled grants.
/// </summary>
public sealed record AgentGrantChanges
{
    /// <summary>Tool-group keys.</summary>
    public IReadOnlyList<string>? ToolGroups { get; init; }

    /// <summary>Single-tool keys.</summary>
    public IReadOnlyList<string>? ToolNames { get; init; }

    /// <summary>Skill slugs.</summary>
    public IReadOnlyList<string>? SkillSlugs { get; init; }

    /// <summary>Knowledge base ids.</summary>
    public IReadOnlyList<Guid>? KnowledgeBaseIds { get; init; }
}

/// <summary>
/// The skills an agent is granted, for runtimes that hand an agent its skills themselves (an external CLI writes them
/// into its workspace) and need nothing else of the agent's grants.
/// </summary>
/// <remarks>Without <c>Tnzi.AI.Skills</c> there are no skill grants: the fallback answers an empty list.</remarks>
public interface IAgentSkillGrants
{
    /// <summary>The slugs of the agent's enabled skill grants, highest priority first, then oldest first.</summary>
    Task<IReadOnlyList<string>> GetSkillSlugsAsync(Guid agentId, CancellationToken ct = default);
}
