namespace Tnzi.AI.Entities;

/// <summary>
/// AI 使用日志实体 - 记录 API 调用和 Token 使用
/// </summary>
public class UsageLog : CreationAuditedEntity<Guid>, IMultiTenant
{
    public Guid? TenantId { get; set; }

    /// <summary>
    /// 这一行用量计在谁的名下（可选）。为空 = 这次调用确实不属于任何用户（系统任务、匿名调用）。
    /// </summary>
    /// <remarks>
    /// 写入时定下且之后不再改：删除线程只解除 <see cref="ThreadId"/>，归属仍在。按用户的用量查询以它为准，
    /// 不要再经 <see cref="ThreadId"/> 去找线程的创建人 —— 没有线程的调用、线程已删除的调用都找不到人。
    /// 刻意不用 <c>CreatorId</c>：很多写入发生在没有登录用户的作用域里（后台运行、按运行令牌认证的回调），
    /// 那里的创建人为空，计量对象却是明确的。
    /// </remarks>
    public Guid? UserId { get; set; }

    /// <summary>
    /// 关联的 Agent ID（可选）
    /// </summary>
    public Guid? AgentId { get; set; }

    /// <summary>
    /// 关联的线程 ID（可选）
    /// </summary>
    public Guid? ThreadId { get; set; }

    /// <summary>
    /// 产生这一行的运行（可选）：外部 CLI 运行是 <c>CliRun</c> 的 id，内建引擎是开了运行追踪时 <c>AgentRun</c> 的 id。
    /// </summary>
    /// <remarks>
    /// 不建外键：两类运行在不同的表里，运行记录清理后用量行仍要留着。不唯一：一次外部 CLI 运行按模型各写一行，
    /// 内建运行审批后续跑也会再写一行。消费方要按运行去重时，自己的唯一键至少带上 <see cref="Model"/>。
    /// </remarks>
    public Guid? RunId { get; set; }

    /// <summary>
    /// 提供商名称
    /// </summary>
    public string Provider { get; set; } = string.Empty;

    /// <summary>
    /// 模型名称
    /// </summary>
    public string Model { get; set; } = string.Empty;

    /// <summary>
    /// 操作类型: Chat, ChatStreaming, AgentRun, WorkflowRun
    /// </summary>
    public string OperationType { get; set; } = string.Empty;

    /// <summary>
    /// 输入 Token 数
    /// </summary>
    public int InputTokens { get; set; }

    /// <summary>
    /// 输出 Token 数
    /// </summary>
    public int OutputTokens { get; set; }

    /// <summary>
    /// 总 Token 数
    /// </summary>
    public int TotalTokens { get; set; }

    /// <summary>
    /// 请求耗时（毫秒）
    /// </summary>
    public long DurationMs { get; set; }

    /// <summary>
    /// 这一行由谁计量、由谁付费。只有 <see cref="UsageMeteringSource.Platform"/> 的行带成本、进预算；
    /// 别的来源只记 token（成本恒为 null）。
    /// </summary>
    public UsageMeteringSource MeteringSource { get; set; }

    /// <summary>
    /// 预估成本（美元），根据模型成本率和 Token 用量在写入时计算
    /// </summary>
    public decimal? EstimatedCostUsd { get; set; }

    /// <summary>
    /// 缓存命中的输入 Token 数（Anthropic/OpenAI prompt caching）
    /// </summary>
    public int CachedInputTokens { get; set; }

    /// <summary>
    /// 缓存创建的输入 Token 数（首次缓存写入的 Token，Anthropic cache_creation_input_tokens）
    /// </summary>
    public int CacheCreationTokens { get; set; }

    /// <summary>
    /// 是否成功
    /// </summary>
    public bool IsSuccess { get; set; }

    /// <summary>
    /// 错误信息（如果失败）
    /// </summary>
    public string? ErrorMessage { get; set; }

    /// <summary>
    /// 请求 IP 地址
    /// </summary>
    public string? IpAddress { get; set; }

    /// <summary>
    /// 用户代理
    /// </summary>
    public string? UserAgent { get; set; }
}
