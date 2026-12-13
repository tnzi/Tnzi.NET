namespace Tnzi.AI.Dtos;

/// <summary>
/// 使用量统计摘要 DTO
/// </summary>
public class UsageSummaryDto
{
    /// <summary>Total requests</summary>
    public long TotalRequests { get; set; }
    /// <summary>Successful requests</summary>
    public long SuccessfulRequests { get; set; }
    /// <summary>Failed requests</summary>
    public long FailedRequests { get; set; }
    /// <summary>Total input tokens</summary>
    public long TotalInputTokens { get; set; }
    /// <summary>Total output tokens</summary>
    public long TotalOutputTokens { get; set; }
    /// <summary>Total tokens (input + output)</summary>
    public long TotalTokens { get; set; }
    /// <summary>Average duration (ms)</summary>
    public double AverageDurationMs { get; set; }
    /// <summary>Success rate (0-1)</summary>
    public double SuccessRate { get; set; }
    /// <summary>Total estimated cost (USD)</summary>
    public decimal TotalEstimatedCostUsd { get; set; }
}

/// <summary>
/// 使用量摘要查询 DTO
/// </summary>
public class UsageSummaryQueryDto
{
    /// <summary>Start time</summary>
    public DateTime StartTime { get; set; }
    /// <summary>End time</summary>
    public DateTime EndTime { get; set; }
    /// <summary>Provider filter</summary>
    public string? Provider { get; set; }
    /// <summary>Model filter</summary>
    public string? Model { get; set; }
    /// <summary>Agent ID filter</summary>
    public Guid? AgentId { get; set; }
    /// <summary>Metering source filter: only rows metered this way (null = all). Only <c>Platform</c> rows carry a cost.</summary>
    public UsageMeteringSource? MeteringSource { get; set; }
}

/// <summary>
/// 使用日志 DTO
/// </summary>
public class UsageLogDto
{
    /// <summary>Log ID</summary>
    public Guid Id { get; set; }
    /// <summary>User the usage is metered to (null = not any user's)</summary>
    public Guid? UserId { get; set; }
    /// <summary>Agent ID</summary>
    public Guid? AgentId { get; set; }
    /// <summary>Thread ID</summary>
    public Guid? ThreadId { get; set; }
    /// <summary>Run that produced the row: a CLI run id or an agent run id (null when unknown)</summary>
    public Guid? RunId { get; set; }
    /// <summary>Provider name</summary>
    public string Provider { get; set; } = string.Empty;
    /// <summary>Model name</summary>
    public string Model { get; set; } = string.Empty;
    /// <summary>Operation type</summary>
    public string OperationType { get; set; } = string.Empty;
    /// <summary>Input tokens</summary>
    public int InputTokens { get; set; }
    /// <summary>Output tokens</summary>
    public int OutputTokens { get; set; }
    /// <summary>Total tokens</summary>
    public int TotalTokens { get; set; }
    /// <summary>Duration (ms)</summary>
    public long DurationMs { get; set; }
    /// <summary>Success</summary>
    public bool IsSuccess { get; set; }
    /// <summary>Error message</summary>
    public string? ErrorMessage { get; set; }
    /// <summary>Creation time</summary>
    public DateTime CreationTime { get; set; }
    /// <summary>Who metered and paid for this row; only <c>Platform</c> rows carry a cost</summary>
    public UsageMeteringSource MeteringSource { get; set; }
    /// <summary>Estimated cost (USD)</summary>
    public decimal? EstimatedCostUsd { get; set; }
    /// <summary>Cached input tokens</summary>
    public int CachedInputTokens { get; set; }
    /// <summary>Cache creation input tokens</summary>
    public int CacheCreationTokens { get; set; }
}

/// <summary>
/// 使用日志查询 DTO
/// </summary>
public class UsageLogQueryDto : PagedQueryDto
{
    /// <summary>Start time</summary>
    public DateTime? StartTime { get; set; }
    /// <summary>End time</summary>
    public DateTime? EndTime { get; set; }
    /// <summary>Provider filter</summary>
    public string? Provider { get; set; }
    /// <summary>Model filter</summary>
    public string? Model { get; set; }
    /// <summary>Operation type filter</summary>
    public string? OperationType { get; set; }
    /// <summary>Success filter</summary>
    public bool? IsSuccess { get; set; }
    /// <summary>Agent ID filter</summary>
    public Guid? AgentId { get; set; }
    /// <summary>User filter: rows metered to this user</summary>
    public Guid? UserId { get; set; }
    /// <summary>Run filter: rows written for this run</summary>
    public Guid? RunId { get; set; }
    /// <summary>Metering source filter: only rows metered this way (null = all). Only <c>Platform</c> rows carry a cost.</summary>
    public UsageMeteringSource? MeteringSource { get; set; }
}

/// <summary>
/// 按提供商分组的使用量统计
/// </summary>
public class ProviderUsageDto
{
    /// <summary>Provider name</summary>
    public string Provider { get; set; } = string.Empty;
    /// <summary>Total requests</summary>
    public long TotalRequests { get; set; }
    /// <summary>Total input tokens</summary>
    public long TotalInputTokens { get; set; }
    /// <summary>Total output tokens</summary>
    public long TotalOutputTokens { get; set; }
    /// <summary>Total tokens</summary>
    public long TotalTokens { get; set; }
    /// <summary>Average duration (ms)</summary>
    public double AverageDurationMs { get; set; }
    /// <summary>Total estimated cost (USD)</summary>
    public decimal TotalEstimatedCostUsd { get; set; }
}

/// <summary>
/// 按模型分组的使用量统计
/// </summary>
public class ModelUsageDto
{
    /// <summary>Provider name</summary>
    public string Provider { get; set; } = string.Empty;
    /// <summary>Model name</summary>
    public string Model { get; set; } = string.Empty;
    /// <summary>Total requests</summary>
    public long TotalRequests { get; set; }
    /// <summary>Total input tokens</summary>
    public long TotalInputTokens { get; set; }
    /// <summary>Total output tokens</summary>
    public long TotalOutputTokens { get; set; }
    /// <summary>Total tokens</summary>
    public long TotalTokens { get; set; }
    /// <summary>Average duration (ms)</summary>
    public double AverageDurationMs { get; set; }
    /// <summary>Total estimated cost (USD)</summary>
    public decimal TotalEstimatedCostUsd { get; set; }
}

/// <summary>
/// 使用量趋势数据点
/// </summary>
public class UsageTrendPointDto
{
    /// <summary>时间点标签（根据粒度不同: "2026-03-12", "2026-W11", "2026-03"）</summary>
    public string Period { get; set; } = string.Empty;

    /// <summary>该时间段起始时间（UTC）</summary>
    public DateTime PeriodStart { get; set; }

    /// <summary>Total requests</summary>
    public long TotalRequests { get; set; }

    /// <summary>Successful requests</summary>
    public long SuccessfulRequests { get; set; }

    /// <summary>Total input tokens</summary>
    public long TotalInputTokens { get; set; }

    /// <summary>Total output tokens</summary>
    public long TotalOutputTokens { get; set; }

    /// <summary>Total tokens</summary>
    public long TotalTokens { get; set; }

    /// <summary>Average duration (ms)</summary>
    public double AverageDurationMs { get; set; }

    /// <summary>Total estimated cost (USD)</summary>
    public decimal TotalEstimatedCostUsd { get; set; }
}

/// <summary>
/// 使用量趋势查询 DTO
/// </summary>
public class UsageTrendQueryDto
{
    /// <summary>Start time (inclusive)</summary>
    public DateTime StartTime { get; set; }

    /// <summary>End time (inclusive)</summary>
    public DateTime EndTime { get; set; }

    /// <summary>时间粒度: Daily / Weekly / Monthly</summary>
    public UsageGranularity Granularity { get; set; } = UsageGranularity.Daily;

    /// <summary>Provider filter (optional)</summary>
    public string? Provider { get; set; }

    /// <summary>Model filter (optional)</summary>
    public string? Model { get; set; }

    /// <summary>Agent ID filter (optional)</summary>
    public Guid? AgentId { get; set; }

    /// <summary>Metering source filter (optional; null = all). Only <c>Platform</c> rows carry a cost.</summary>
    public UsageMeteringSource? MeteringSource { get; set; }
}

/// <summary>
/// 按 Agent 分组的使用量统计
/// </summary>
public class AgentUsageDto
{
    /// <summary>Agent ID</summary>
    public Guid AgentId { get; set; }

    /// <summary>Agent name (populated by service)</summary>
    public string AgentName { get; set; } = string.Empty;

    /// <summary>Total requests</summary>
    public long TotalRequests { get; set; }

    /// <summary>Total input tokens</summary>
    public long TotalInputTokens { get; set; }

    /// <summary>Total output tokens</summary>
    public long TotalOutputTokens { get; set; }

    /// <summary>Total tokens</summary>
    public long TotalTokens { get; set; }

    /// <summary>Average duration (ms)</summary>
    public double AverageDurationMs { get; set; }

    /// <summary>Success rate (0-1)</summary>
    public double SuccessRate { get; set; }

    /// <summary>Total estimated cost (USD)</summary>
    public decimal TotalEstimatedCostUsd { get; set; }
}

/// <summary>
/// 成本摘要 DTO - 按时段汇总成本
/// </summary>
public class CostSummaryDto
{
    /// <summary>Total estimated cost (USD)</summary>
    public decimal TotalCostUsd { get; set; }

    /// <summary>Total requests with cost data</summary>
    public long TotalRequests { get; set; }

    /// <summary>Total input tokens</summary>
    public long TotalInputTokens { get; set; }

    /// <summary>Total output tokens</summary>
    public long TotalOutputTokens { get; set; }

    /// <summary>Average cost per request (USD)</summary>
    public decimal AverageCostPerRequest { get; set; }

    /// <summary>Cost breakdown by provider</summary>
    public List<ProviderCostDto> ByProvider { get; set; } = [];

    /// <summary>Cost breakdown by model</summary>
    public List<ModelCostDto> ByModel { get; set; } = [];
}

/// <summary>
/// 按提供商的成本分组
/// </summary>
public class ProviderCostDto
{
    /// <summary>Provider name</summary>
    public string Provider { get; set; } = string.Empty;
    /// <summary>Total cost (USD)</summary>
    public decimal TotalCostUsd { get; set; }
    /// <summary>Request count</summary>
    public long TotalRequests { get; set; }
    /// <summary>Percentage of total cost</summary>
    public decimal CostPercentage { get; set; }
}

/// <summary>
/// 按模型的成本分组
/// </summary>
public class ModelCostDto
{
    /// <summary>Provider name</summary>
    public string Provider { get; set; } = string.Empty;
    /// <summary>Model name</summary>
    public string Model { get; set; } = string.Empty;
    /// <summary>Total cost (USD)</summary>
    public decimal TotalCostUsd { get; set; }
    /// <summary>Request count</summary>
    public long TotalRequests { get; set; }
    /// <summary>Total input tokens</summary>
    public long TotalInputTokens { get; set; }
    /// <summary>Total output tokens</summary>
    public long TotalOutputTokens { get; set; }
    /// <summary>Percentage of total cost</summary>
    public decimal CostPercentage { get; set; }
}
