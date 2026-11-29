using System.Linq.Expressions;

namespace Tnzi.AI.Services;

/// <summary>
/// What every kind of agent grant shares: which grant rows a caller may read, the order every list is in, the reconcile of
/// a desired set, and the per-grant governance.
/// </summary>
/// <remarks>
/// <para>
/// Reading: a tenant caller also sees the grants of the host's shared agent definitions (agents synchronised from YAML), as
/// the agents themselves are visible to it; see <see cref="SharedAgentScope"/>. The scope is resolved on every call because
/// the tenant can change within a request. Writing goes through the global filters: a tenant cannot change the grants of a
/// shared definition.
/// </para>
/// <para>
/// Reconcile: a list describes the set of <b>enabled</b> grants. Grants in both the current and the desired set are left
/// untouched (an administrator's priority and enabled state survive); enabled grants missing from the desired set are
/// removed (the repository's soft delete); disabled grants named by the desired set are enabled again, and disabled grants
/// it does not name are kept as they are (they are removed through <see cref="DeleteGrantAsync"/>).
/// </para>
/// </remarks>
public abstract class AgentGrantKindBase<TGrant> : IAgentGrantKind
    where TGrant : MultiTenantAuditedEntity<Guid>, IGrantEnableState
{
    private readonly IOptions<MultiTenancyOptions>? _multiTenancyOptions;
    private readonly ICurrentTenant? _currentTenant;
    private readonly ICurrentUser? _currentUser;

    protected AgentGrantKindBase(
        IRepository<TGrant, Guid> grants,
        IOptions<MultiTenancyOptions>? multiTenancyOptions,
        ICurrentTenant? currentTenant,
        ICurrentUser? currentUser)
    {
        Grants = Check.NotNull(grants);
        _multiTenancyOptions = multiTenancyOptions;
        _currentTenant = currentTenant;
        _currentUser = currentUser;
    }

    /// <summary>The grant rows of this kind.</summary>
    protected IRepository<TGrant, Guid> Grants { get; }

    /// <inheritdoc />
    public abstract GrantResourceType ResourceType { get; }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, AgentGrantsProjection>> GetGrantsAsync(
        IReadOnlyList<Guid> agentIds, CancellationToken ct = default)
    {
        Check.NotNull(agentIds);
        if (agentIds.Count == 0)
        {
            return new Dictionary<Guid, AgentGrantsProjection>();
        }

        var grants = await LoadEnabledAsync(agentIds, ct);
        return grants
            .GroupBy(g => g.AgentId)
            .ToDictionary(group => group.Key, group => Project(Ordered(group)));
    }

    /// <inheritdoc />
    public async Task<AgentGrantListDto> ListGrantsAsync(Guid agentId, CancellationToken ct = default)
    {
        // The same visibility as the projection, disabled grants included: governance has to see a disabled grant to enable or delete it
        var grants = await ReadScope().ApplyToAgentChildren(Grants.AsQueryable()).Where(g => g.AgentId == agentId).ToListAsync(ct);
        return List(Ordered(grants));
    }

    /// <inheritdoc />
    public abstract Task ReconcileAsync(Guid agentId, AgentGrantChanges changes, CancellationToken ct = default);

    /// <inheritdoc />
    public Task<bool> SetGrantEnabledAsync(Guid grantId, bool enabled, CancellationToken ct = default)
        => MutateAsync(grantId, g => g.IsEnabled = enabled, ct);

    /// <inheritdoc />
    public Task<bool> SetGrantPriorityAsync(Guid grantId, int priority, CancellationToken ct = default)
        => MutateAsync(grantId, g => g.Priority = priority, ct);

    /// <inheritdoc />
    public async Task<bool> DeleteGrantAsync(Guid grantId, CancellationToken ct = default)
    {
        var grant = await Grants.GetAsync(grantId, ct);
        if (grant == null) return false;

        await Grants.DeleteAsync(grant, ct);
        return true;
    }

    /// <inheritdoc />
    public abstract Task<IReadOnlyList<AgentGrantUsageDto>> GetAgentsUsingAsync(string resourceKey, CancellationToken ct = default);

    /// <summary>One agent's enabled grants of this kind, already ordered, as a projection that fills only this kind's lists.</summary>
    protected abstract AgentGrantsProjection Project(IReadOnlyList<TGrant> orderedGrants);

    /// <summary>One agent's grants of this kind, already ordered, as a listing that fills only this kind's lists.</summary>
    protected abstract AgentGrantListDto List(IReadOnlyList<TGrant> orderedGrants);

    /// <summary>The enabled grants of <paramref name="agentIds"/> the caller may see, in no particular order.</summary>
    protected async Task<List<TGrant>> LoadEnabledAsync(IReadOnlyList<Guid> agentIds, CancellationToken ct)
    {
        var ids = agentIds.Distinct().ToList();
        var rows = ReadScope().ApplyToAgentChildren(Grants.AsQueryable());

        // A single agent reads with an equality rather than IN: the hot path (one agent per turn) keeps the plan it always had
        return ids.Count == 1
            ? await rows.Where(g => g.AgentId == ids[0] && g.IsEnabled).ToListAsync(ct)
            : await rows.Where(g => ids.Contains(g.AgentId) && g.IsEnabled).ToListAsync(ct);
    }

    /// <summary>The order of every grant list: priority descending, then creation time ascending.</summary>
    protected static List<TGrant> Ordered(IEnumerable<TGrant> grants)
        => grants.OrderByDescending(g => g.Priority).ThenBy(g => g.CreationTime).ToList();

    /// <summary>The governance view of grants already in order.</summary>
    protected static List<AgentGrantDto> ToGrantDtos(IEnumerable<TGrant> orderedGrants, Func<TGrant, string> keySelector)
        => orderedGrants
            .Select(g => new AgentGrantDto { Id = g.Id, Key = keySelector(g), IsEnabled = g.IsEnabled, Priority = g.Priority })
            .ToList();

    /// <summary>
    /// Makes the enabled grants among <paramref name="current"/> rows equal <paramref name="desired"/> (null leaves them as they are);
    /// see the class remarks for disabled grants.
    /// </summary>
    /// <param name="agentId">The agent.</param>
    /// <param name="desired">The keys that should be enabled; null = unchanged.</param>
    /// <param name="current">The rows of the agent this list governs (a kind with two lists filters to one of them).</param>
    /// <param name="keyOf">A row's key.</param>
    /// <param name="create">A new enabled row for a key, priority 0.</param>
    /// <param name="comparer">Key equality (ordinal for strings).</param>
    /// <param name="ct">Cancellation.</param>
    protected async Task ReconcileKeysAsync<TKey>(
        Guid agentId,
        IReadOnlyList<TKey>? desired,
        Expression<Func<TGrant, bool>> current,
        Func<TGrant, TKey> keyOf,
        Func<TKey, TGrant> create,
        IEqualityComparer<TKey> comparer,
        CancellationToken ct)
        where TKey : notnull
    {
        if (desired == null) return; // null → 不变

        var rows = await Grants.ToListAsync(current, ct);
        var wanted = desired.Distinct(comparer).ToList();
        var wantedSet = wanted.ToHashSet(comparer);

        // 删除：当前已启用、目标无。禁用条目不在目标集中 = 原样保留。
        foreach (var grant in rows.Where(g => g.IsEnabled && !wantedSet.Contains(keyOf(g))).ToList())
            await Grants.DeleteAsync(grant, ct);

        // 重新启用：目标包含、但现有条目被禁用 → 把「授权 X」的意图落实（否则投影永远过滤掉它）。保留 Priority，仅翻转 IsEnabled。
        foreach (var grant in rows.Where(g => !g.IsEnabled && wantedSet.Contains(keyOf(g))))
        {
            grant.IsEnabled = true;
            await Grants.UpdateAsync(grant, ct);
        }

        // 新增：目标有、当前无（保留两侧都有的现有条目，不动其 Priority/IsEnabled）。
        var existing = rows.Select(keyOf).ToHashSet(comparer);
        var toInsert = wanted.Where(key => !existing.Contains(key)).Select(create).ToList();
        if (toInsert.Count > 0)
            await Grants.InsertManyAsync(toInsert, ct);
    }

    /// <summary>同一 Agent 可能经两条授权命中同一键（工具组与单工具），按 Agent 去重后按名称排序。</summary>
    protected static List<AgentGrantUsageDto> DistinctByAgent(IEnumerable<AgentGrantUsageDto> rows)
        => rows
            .GroupBy(r => r.AgentId)
            .Select(g => g.First())
            .OrderBy(r => r.AgentName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(r => r.AgentId)
            .ToList();

    private SharedAgentScope ReadScope() => SharedAgentScope.Resolve(_multiTenancyOptions, _currentTenant, _currentUser);

    private async Task<bool> MutateAsync(Guid grantId, Action<TGrant> mutate, CancellationToken ct)
    {
        var grant = await Grants.GetAsync(grantId, ct);
        if (grant == null) return false;

        mutate(grant);
        await Grants.UpdateAsync(grant, ct);
        return true;
    }
}

/// <summary>The skill grants of a host without <c>Tnzi.AI.Skills</c>: there are none.</summary>
public sealed class NoSkillGrants : IAgentSkillGrants
{
    /// <inheritdoc />
    public Task<IReadOnlyList<string>> GetSkillSlugsAsync(Guid agentId, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<string>>([]);
}
