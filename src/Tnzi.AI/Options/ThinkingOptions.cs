namespace Tnzi.AI.Options;

/// <summary>
/// Thinking/reasoning 配置选项
/// </summary>
public class ThinkingOptions
{
    /// <summary>
    /// 推理强度等级。None = 不启用推理。
    /// </summary>
    public ReasoningEffort Effort { get; set; } = ReasoningEffort.None;

    /// <summary>
    /// 最大推理 Token 预算（可选，Provider 特定）
    /// </summary>
    public int? BudgetTokens { get; set; }
}
