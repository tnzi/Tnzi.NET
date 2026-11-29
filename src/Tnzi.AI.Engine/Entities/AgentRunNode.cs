namespace Tnzi.AI.Engine.Entities;

/// <summary>
/// 运行图中的一个节点实例。
/// 记录每个执行步骤的输入/输出/状态。
/// </summary>
public class AgentRunNode : CreationAuditedEntity<Guid>, IMultiTenant
{
    /// <summary>租户 ID</summary>
    public Guid? TenantId { get; set; }

    /// <summary>关联的 Run ID</summary>
    public Guid RunId { get; set; }

    /// <summary>节点类型（agent/review/approval/router/synthesize/...）</summary>
    public string NodeType { get; set; } = string.Empty;

    /// <summary>节点名称（Workflow 步骤名）</summary>
    public string NodeName { get; set; } = string.Empty;

    /// <summary>稳定节点键（跨恢复/重试保持一致）</summary>
    public string? NodeKey { get; set; }

    /// <summary>执行的 Agent ID（如果是 agent 节点）</summary>
    public Guid? AgentId { get; set; }

    /// <summary>节点状态</summary>
    public AgentRunNodeStatus Status { get; set; }

    /// <summary>输入摘要</summary>
    public string? InputSummary { get; set; }

    /// <summary>输出内容</summary>
    public string? Output { get; set; }

    /// <summary>输入 Token 用量</summary>
    public int InputTokens { get; set; }

    /// <summary>输出 Token 用量</summary>
    public int OutputTokens { get; set; }

    /// <summary>耗时（毫秒）</summary>
    public long DurationMs { get; set; }

    /// <summary>错误信息</summary>
    public string? Error { get; set; }

    /// <summary>等待输入类型（例如 approval / human_input）</summary>
    public string? AwaitingInputKind { get; set; }

    /// <summary>重试次数</summary>
    public int RetryCount { get; set; }

    /// <summary>执行顺序</summary>
    public int OrderIndex { get; set; }

    /// <summary>父节点 ID（用于表示节点层级关系）</summary>
    public Guid? ParentNodeId { get; set; }

    /// <summary>关联的 Run</summary>
    public AgentRun Run { get; set; } = null!;
}
