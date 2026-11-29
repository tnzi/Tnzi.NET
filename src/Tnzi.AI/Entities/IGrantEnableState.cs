namespace Tnzi.AI.Entities;

/// <summary>
/// grant junction 实体的公共形状：所属 Agent、启用状态与优先级。让 <c>AgentGrantService</c> 的 reconcile 可以泛型地
/// "重新启用被禁用但仍被请求"的条目，授权贡献者（<c>AgentGrantContributorBase</c>）可以泛型地按 Agent 读出已启用的条目。
/// The common shape of a grant junction entity: its agent, enabled flag and priority. Lets <c>AgentGrantService</c>
/// reconcile re-enable disabled-but-still-desired grants and the grant contributors read an agent's enabled grants generically.
/// </summary>
public interface IGrantEnableState
{
    /// <summary>被授权的 Agent。The Agent this grant belongs to.</summary>
    Guid AgentId { get; set; }

    /// <summary>是否启用本条授权。Whether this grant is enabled.</summary>
    bool IsEnabled { get; set; }

    /// <summary>授权优先级（越大越优先），用于投影排序与冲突决胜。Grant priority (higher wins), used for projection ordering.</summary>
    int Priority { get; set; }
}
