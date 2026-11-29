using System.Text.Json.Nodes;

namespace Tnzi.AI.Services;

/// <summary>
/// 推理参数写进 OpenAI 兼容请求体的形态。
/// </summary>
public enum ThinkingPayloadFormat
{
    /// <summary>不注入：推理常开或靠内联 &lt;think&gt; 标签的厂商（Kimi / GLM / MiniMax）</summary>
    None = 0,

    /// <summary>OpenAI Chat Completions：顶层字符串 <c>reasoning_effort</c></summary>
    OpenAI = 1,

    /// <summary>Gemini OpenAI 兼容端点：<c>extra_body.google.thinking_config</c></summary>
    Gemini = 2,

    /// <summary>通义千问 DashScope 兼容端点：顶层 <c>enable_thinking</c> + <c>thinking_budget</c></summary>
    Qwen = 3,

    /// <summary>DeepSeek：推理常开，不注入；但多轮工具调用要求每条助手消息都带 <c>reasoning_content</c></summary>
    DeepSeek = 4,

    /// <summary>Anthropic：原生协议经 <c>ChatOptions.Reasoning</c> 处理，OpenAI 兼容请求体不动</summary>
    Anthropic = 5
}

/// <summary>
/// 按提供商条目（名字 / 类型 / BaseUrl 主机）与模型名识别 <see cref="ThinkingPayloadFormat"/>。
/// </summary>
/// <remarks>
/// 部署里的条目多半叫 "gemini-prod"、"MyProxy" 这类名字并经 OpenAI 兼容端点接入，按条目名精确匹配几乎什么都认不出，
/// 认不出就落到 OpenAI 形态。
/// </remarks>
[ExperimentalApi(Reason = "AI abstractions are evolving")]
public static class ThinkingPayloadFormats
{
    /// <summary>识别格式；什么都认不出时按 OpenAI 兼容处理。</summary>
    /// <param name="name">提供商条目名</param>
    /// <param name="providerType">提供商类型（协议实现名），没有时为 null</param>
    /// <param name="baseUrl">端点地址，取它的主机</param>
    /// <param name="model">本次请求的模型</param>
    public static ThinkingPayloadFormat Resolve(string? name, string? providerType, string? baseUrl, string? model)
    {
        var host = Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) ? uri.Host : null;

        bool Named(params string[] fragments) => fragments.Any(f => Contains(providerType, f) || Contains(name, f));
        bool Hosted(params string[] fragments) => fragments.Any(f => Contains(host, f));
        bool Model(params string[] prefixes) => prefixes.Any(p => model?.StartsWith(p, StringComparison.OrdinalIgnoreCase) == true);

        if (Named("anthropic") || Hosted("anthropic.com"))
            return ThinkingPayloadFormat.Anthropic;
        if (Named("deepseek") || Hosted("deepseek") || Model("deepseek"))
            return ThinkingPayloadFormat.DeepSeek;
        if (Named("gemini", "google") || Hosted("googleapis") || Model("gemini"))
            return ThinkingPayloadFormat.Gemini;
        if (Named("qwen", "dashscope", "alibaba", "aliyun") || Hosted("dashscope", "aliyuncs") || Model("qwen", "qwq"))
            return ThinkingPayloadFormat.Qwen;
        if (Named("kimi", "moonshot", "glm", "zhipu", "minimax") || Hosted("moonshot", "bigmodel", "zhipu", "minimax")
            || Model("kimi", "glm", "minimax", "abab"))
            return ThinkingPayloadFormat.None;

        return ThinkingPayloadFormat.OpenAI;
    }

    private static bool Contains(string? value, string fragment)
        => !string.IsNullOrEmpty(value) && value.Contains(fragment, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// 一个推理强度在 OpenAI 兼容请求体里落成哪些顶层字段 —— 框架里唯一的一张映射表。
/// </summary>
/// <remarks>
/// <para>
/// 聊天 / Agent 路径（<c>Tnzi.AI</c> 的 <c>ThinkingRequestPolicy</c>，改写 SDK 发出的请求体）与核心的
/// <see cref="OpenAiCompatibleAiUtility"/>（自己拼请求体）都从这里取字段，同一个提供商、同一个模型、同一档强度
/// 在两条路上发出去的一样。
/// </para>
/// <para>
/// 这里只管「怎么写」，不管「该不该写」：模型收不收推理强度由调用方先问 <see cref="ModelCapabilities"/>
/// （支持推理且不是常开的才写）。
/// </para>
/// </remarks>
[ExperimentalApi(Reason = "AI abstractions are evolving")]
public static class ThinkingPayload
{
    /// <summary>
    /// 本类会写的全部顶层字段名。改写已有请求体时先去掉这些，再写 <see cref="BuildFields"/> 的结果，避免同一个字段出现两次。
    /// </summary>
    public static IReadOnlyList<string> FieldNames { get; } =
        ["extra_body", "reasoning", "reasoning_effort", "enable_thinking", "thinking_budget"];

    /// <summary>
    /// 这一档强度在 <paramref name="format"/> 下要写的顶层字段；不写任何东西时为 <see langword="null"/>
    /// （<see cref="ReasoningEffort.None"/>，或形态是 <see cref="ThinkingPayloadFormat.None"/> /
    /// <see cref="ThinkingPayloadFormat.DeepSeek"/> / <see cref="ThinkingPayloadFormat.Anthropic"/>）。
    /// </summary>
    /// <param name="format">请求体形态（<see cref="ThinkingPayloadFormats.Resolve"/>）</param>
    /// <param name="effort">推理强度</param>
    /// <param name="budgetTokens">显式推理预算；只有按预算表达强度的形态（Gemini 2.5、通义）用它，null 时按强度取表</param>
    /// <param name="model">本次请求的模型（Gemini 2.5 与之后的家族收的字段不同）</param>
    /// <returns>新建的对象，调用方可以随意改动</returns>
    public static JsonObject? BuildFields(ThinkingPayloadFormat format, ReasoningEffort effort, int? budgetTokens, string? model)
    {
        if (effort == ReasoningEffort.None)
        {
            return null;
        }

        return format switch
        {
            // OpenAI Chat Completions 收顶层 reasoning_effort；嵌套的 { "reasoning": { "effort": ... } } 属于 Responses API，这里不发
            ThinkingPayloadFormat.OpenAI => new JsonObject { ["reasoning_effort"] = MapOpenAIEffort(effort) },
            ThinkingPayloadFormat.Gemini => new JsonObject
            {
                ["extra_body"] = new JsonObject
                {
                    ["google"] = new JsonObject { ["thinking_config"] = GeminiThinkingConfig(effort, budgetTokens, model) }
                }
            },
            ThinkingPayloadFormat.Qwen => new JsonObject
            {
                ["enable_thinking"] = true,
                ["thinking_budget"] = budgetTokens ?? MapQwenBudget(effort)
            },
            // None：推理常开或内联 <think> 的厂商不收参数；DeepSeek 常开；Anthropic 走原生协议的 ChatOptions.Reasoning
            _ => null
        };
    }

    /// <summary>
    /// Gemini 2.5 收 <c>thinking_budget</c>，之后的家族收 <c>thinking_level</c>；只发其中一个。
    /// </summary>
    private static JsonObject GeminiThinkingConfig(ReasoningEffort effort, int? budgetTokens, string? model)
    {
        var config = new JsonObject { ["include_thoughts"] = true };
        if (model?.Contains("gemini-2.", StringComparison.OrdinalIgnoreCase) == true)
        {
            config["thinking_budget"] = budgetTokens ?? MapGeminiBudget(effort);
        }
        else
        {
            config["thinking_level"] = MapGeminiEffort(effort);
        }

        return config;
    }

    private static string MapOpenAIEffort(ReasoningEffort effort) => effort switch
    {
        ReasoningEffort.Low => "low",
        ReasoningEffort.Medium => "medium",
        ReasoningEffort.High => "high",
        ReasoningEffort.Max => "high",
        _ => "none"
    };

    /// <summary>Gemini 3 起的 thinking_level：与 Gemini 文档里 reasoning_effort → thinking_level 的对应一致（Pro 不收 minimal）</summary>
    private static string MapGeminiEffort(ReasoningEffort effort) => effort switch
    {
        ReasoningEffort.Low => "low",
        ReasoningEffort.Medium => "medium",
        ReasoningEffort.High => "high",
        ReasoningEffort.Max => "high",
        _ => "low"
    };

    /// <summary>Gemini 2.5 的 thinking_budget：与 Gemini 文档里 reasoning_effort → thinking_budget 的对应一致</summary>
    private static int MapGeminiBudget(ReasoningEffort effort) => effort switch
    {
        ReasoningEffort.Low => 1024,
        ReasoningEffort.Medium => 8192,
        _ => 24576
    };

    private static int MapQwenBudget(ReasoningEffort effort) => effort switch
    {
        ReasoningEffort.Low => 512,
        ReasoningEffort.Medium => 4096,
        ReasoningEffort.High => 16384,
        ReasoningEffort.Max => 32768,
        _ => 0
    };
}
