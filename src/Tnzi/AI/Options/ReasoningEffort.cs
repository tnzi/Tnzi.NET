namespace Tnzi.AI.Options;

/// <summary>
/// 推理强度等级（框架的统一词表；各提供商的请求形态由 <see cref="Services.ThinkingPayload"/> 映射）。
/// </summary>
/// <remarks>
/// 放在框架核心：核心的 <see cref="Services.IAiUtility"/> 实现与 <c>Tnzi.AI</c> 的聊天 / Agent 路径用同一套档位。
/// 按名字读用 <see cref="ReasoningEfforts.TryParse"/>。
/// </remarks>
public enum ReasoningEffort
{
    /// <summary>不启用推理</summary>
    None = 0,

    /// <summary>低强度推理</summary>
    Low = 1,

    /// <summary>中等强度推理</summary>
    Medium = 2,

    /// <summary>高强度推理（深度推理）</summary>
    High = 3,

    /// <summary>最高强度（Anthropic Opus / OpenAI xhigh）</summary>
    Max = 4
}

/// <summary>
/// 按名字读 <see cref="ReasoningEffort"/>：<c>none</c> / <c>low</c> / <c>medium</c> / <c>high</c> / <c>max</c>，不分大小写、忽略首尾空白。
/// </summary>
[ExperimentalApi(Reason = "AI abstractions are evolving")]
public static class ReasoningEfforts
{
    /// <summary>认得的名字，按档位从低到高（小写，可直接放进提示与校验消息）。</summary>
    public static IReadOnlyList<string> Names { get; } =
        [.. Enum.GetValues<ReasoningEffort>().Select(e => e.ToString().ToLowerInvariant())];

    /// <summary>
    /// 读一个强度名。只认 <see cref="Names"/> 里的名字：数字（<c>"3"</c>）、组合（<c>"low,high"</c>）、空白与别的词（<c>xhigh</c>、<c>minimal</c>）都读不出。
    /// </summary>
    /// <param name="value">强度名；null 或空白读不出。</param>
    /// <param name="effort">读出的档位；读不出时为 <see cref="ReasoningEffort.None"/>。</param>
    /// <returns>读出时为 <see langword="true"/>。</returns>
    public static bool TryParse(string? value, out ReasoningEffort effort)
    {
        effort = ReasoningEffort.None;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        // 按名字逐个比，不用 Enum.TryParse：它还认数字（"3"）和逗号组合（"low, medium" 读成 3 = High）
        var name = value.Trim();
        foreach (var candidate in Enum.GetValues<ReasoningEffort>())
        {
            if (string.Equals(candidate.ToString(), name, StringComparison.OrdinalIgnoreCase))
            {
                effort = candidate;
                return true;
            }
        }

        return false;
    }
}
