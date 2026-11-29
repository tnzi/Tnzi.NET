namespace Tnzi.Tests.AI;

/// <summary>
/// 推理强度的名字（<see cref="ReasoningEfforts"/>）、调用与默认的优先级（<see cref="AiUtilityEffort"/>）
/// 与各提供商的请求字段（<see cref="ThinkingPayload"/>）。
/// </summary>
public class ReasoningEffortsTests
{
    [Theory]
    [InlineData("none", ReasoningEffort.None)]
    [InlineData("low", ReasoningEffort.Low)]
    [InlineData("Medium", ReasoningEffort.Medium)]
    [InlineData(" HIGH ", ReasoningEffort.High)]
    [InlineData("max", ReasoningEffort.Max)]
    public void TryParse_KnownNames(string value, ReasoningEffort expected)
    {
        Assert.True(ReasoningEfforts.TryParse(value, out var effort));
        Assert.Equal(expected, effort);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("3")]
    [InlineData("low, medium")]
    [InlineData("xhigh")]
    [InlineData("minimal")]
    public void TryParse_AnythingElse_IsNotRead(string? value)
    {
        Assert.False(ReasoningEfforts.TryParse(value, out var effort));
        Assert.Equal(ReasoningEffort.None, effort);
    }

    [Fact]
    public void Names_AreTheFiveLowercaseNamesInOrder()
        => Assert.Equal(["none", "low", "medium", "high", "max"], ReasoningEfforts.Names);

    [Theory]
    [InlineData("high", "low", ReasoningEffort.High)]  // 调用优先
    [InlineData(null, "low", ReasoningEffort.Low)]     // 调用没设，用默认
    [InlineData("  ", "max", ReasoningEffort.Max)]     // 空白等于没设
    [InlineData("turbo", "low", ReasoningEffort.Low)]  // 调用上认不出，当作没设
    [InlineData("none", "high", ReasoningEffort.None)] // none 是一个明确的选择，不回落到默认
    public void Resolve_CallThenDefault(string? call, string? configured, ReasoningEffort expected)
        => Assert.Equal(expected, AiUtilityEffort.Resolve(call, configured));

    [Theory]
    [InlineData(null, null)]
    [InlineData("", " ")]
    [InlineData("turbo", null)]
    [InlineData(null, "turbo")]
    public void Resolve_NothingUsable_IsNull(string? call, string? configured)
        => Assert.Null(AiUtilityEffort.Resolve(call, configured));

    [Theory]
    [InlineData(ReasoningEffort.Low, "low")]
    [InlineData(ReasoningEffort.Medium, "medium")]
    [InlineData(ReasoningEffort.High, "high")]
    [InlineData(ReasoningEffort.Max, "high")]
    public void BuildFields_OpenAI_IsTopLevelReasoningEffort(ReasoningEffort effort, string expected)
    {
        var fields = ThinkingPayload.BuildFields(ThinkingPayloadFormat.OpenAI, effort, budgetTokens: null, model: "o3");

        Assert.NotNull(fields);
        Assert.Equal(expected, (string?)fields["reasoning_effort"]);
        Assert.Single(fields);
    }

    [Fact]
    public void BuildFields_Gemini3_UsesThinkingLevel_Gemini25_UsesBudget()
    {
        var level = ThinkingPayload.BuildFields(ThinkingPayloadFormat.Gemini, ReasoningEffort.High, null, "gemini-3-pro-preview")!;
        var budget = ThinkingPayload.BuildFields(ThinkingPayloadFormat.Gemini, ReasoningEffort.Low, null, "gemini-2.5-pro")!;
        var explicitBudget = ThinkingPayload.BuildFields(ThinkingPayloadFormat.Gemini, ReasoningEffort.Low, 2000, "gemini-2.5-pro")!;

        Assert.Equal("high", (string?)level["extra_body"]!["google"]!["thinking_config"]!["thinking_level"]);
        Assert.Equal(1024, (int?)budget["extra_body"]!["google"]!["thinking_config"]!["thinking_budget"]);
        Assert.Equal(2000, (int?)explicitBudget["extra_body"]!["google"]!["thinking_config"]!["thinking_budget"]);
    }

    [Theory]
    [InlineData(ReasoningEffort.Low, 512)]
    [InlineData(ReasoningEffort.Medium, 4096)]
    [InlineData(ReasoningEffort.High, 16384)]
    [InlineData(ReasoningEffort.Max, 32768)]
    public void BuildFields_Qwen_EnablesThinkingWithABudget(ReasoningEffort effort, int budget)
    {
        var fields = ThinkingPayload.BuildFields(ThinkingPayloadFormat.Qwen, effort, null, "qwen3-max")!;

        Assert.True((bool?)fields["enable_thinking"]);
        Assert.Equal(budget, (int?)fields["thinking_budget"]);
    }

    [Theory]
    [InlineData(ThinkingPayloadFormat.None)]
    [InlineData(ThinkingPayloadFormat.DeepSeek)]
    [InlineData(ThinkingPayloadFormat.Anthropic)]
    public void BuildFields_FormatsThatTakeNoFields_AreNull(ThinkingPayloadFormat format)
        => Assert.Null(ThinkingPayload.BuildFields(format, ReasoningEffort.High, null, "any"));

    [Fact]
    public void BuildFields_EffortNone_IsNull()
        => Assert.Null(ThinkingPayload.BuildFields(ThinkingPayloadFormat.OpenAI, ReasoningEffort.None, null, "o3"));

    [Fact]
    public void BuildFields_OnlyWritesDeclaredFieldNames()
    {
        foreach (var format in Enum.GetValues<ThinkingPayloadFormat>())
        foreach (var model in new[] { "o3", "gemini-2.5-pro", "gemini-3-pro" })
        {
            var fields = ThinkingPayload.BuildFields(format, ReasoningEffort.High, null, model);
            if (fields is null)
            {
                continue;
            }

            foreach (var (name, _) in fields)
            {
                Assert.Contains(name, ThinkingPayload.FieldNames);
            }
        }
    }
}
