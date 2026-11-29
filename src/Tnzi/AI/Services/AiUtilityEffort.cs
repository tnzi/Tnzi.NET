namespace Tnzi.AI.Services;

/// <summary>
/// 一次 <see cref="IAiUtility"/> 调用实际用的推理强度：<see cref="AiUtilityCallOptions.Effort"/> 优先，
/// 其次 <see cref="AiUtilityOptions.Effort"/>，都没有时为 <see langword="null"/>（请求不带推理参数）。
/// </summary>
/// <remarks>
/// 每个 <see cref="IAiUtility"/> 实现都按这条规则取强度，自定义实现也应如此。认不出的名字不让调用失败：
/// 调用上的记 Warning 后当作没设置（默认值照常生效），默认值上的记 Warning 后不带强度
/// （默认值本该已被 <see cref="AiUtilityOptionsValidator"/> 拦下，这里只兜运行中改坏的配置）。
/// </remarks>
[ExperimentalApi(Reason = "AI abstractions are evolving")]
public static class AiUtilityEffort
{
    /// <summary>按「调用 → 默认」取本次调用的推理强度。</summary>
    /// <param name="callEffort">本次调用的 <see cref="AiUtilityCallOptions.Effort"/></param>
    /// <param name="defaultEffort"><see cref="AiUtilityOptions.Effort"/></param>
    /// <param name="logger">认不出的名字记在这里；null 时不记</param>
    public static ReasoningEffort? Resolve(string? callEffort, string? defaultEffort, ILogger? logger = null)
    {
        if (!string.IsNullOrWhiteSpace(callEffort))
        {
            if (ReasoningEfforts.TryParse(callEffort, out var requested))
            {
                return requested;
            }

            logger?.LogWarning(
                "IAiUtility call effort '{Effort}' is not a reasoning effort ({Known}); ignored, the AI:Utility:Effort default applies.",
                callEffort.Trim(), string.Join(", ", ReasoningEfforts.Names));
        }

        if (!string.IsNullOrWhiteSpace(defaultEffort))
        {
            if (ReasoningEfforts.TryParse(defaultEffort, out var configured))
            {
                return configured;
            }

            logger?.LogWarning(
                "AI:Utility:Effort '{Effort}' is not a reasoning effort ({Known}); the call is sent without one.",
                defaultEffort.Trim(), string.Join(", ", ReasoningEfforts.Names));
        }

        return null;
    }
}
