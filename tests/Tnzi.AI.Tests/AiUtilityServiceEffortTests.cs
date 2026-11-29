using System.Net;
using System.Text;

namespace Tnzi.AI.Tests;

/// <summary>
/// <see cref="AiUtilityService"/> 的推理强度：<see cref="AiUtilityCallOptions.Effort"/> 优先、<see cref="AiUtilityOptions.Effort"/> 兜底、
/// 都没有时请求里没有任何推理参数。断言的是线上真正发出去的请求体（真实的 SDK 与提供商装配，只换掉最底层的 HTTP）。
/// </summary>
public class AiUtilityServiceEffortTests
{
    private readonly Mock<IChatClientFactory> _factory = new();

    // ------------------------------------------------------------------
    // OpenAI 兼容（调用方自带提供商，走真实的 OpenAIChatClientProvider）
    // ------------------------------------------------------------------

    [Fact]
    public async Task CallEffort_IsSentAsReasoningEffort()
    {
        var (service, handler) = InlineService(new AiUtilityOptions());

        var result = await service.ExecuteAsync("system", "user", Call("o4-mini", effort: "high"));

        result.ShouldBe("answer");
        Body(handler).GetProperty("reasoning_effort").GetString().ShouldBe("high");
    }

    [Fact]
    public async Task NoEffortAnywhere_SendsNoReasoningParameter()
    {
        var (service, handler) = InlineService(new AiUtilityOptions());

        await service.ExecuteAsync("system", "user", Call("o4-mini"));

        AssertNoReasoningFields(Body(handler));
    }

    [Fact]
    public async Task ConfiguredDefault_AppliesWhenTheCallLeavesItUnset()
    {
        var (service, handler) = InlineService(new AiUtilityOptions { Effort = "low" });

        await service.ExecuteAsync("system", "user", Call("o4-mini"));

        Body(handler).GetProperty("reasoning_effort").GetString().ShouldBe("low");
    }

    [Fact]
    public async Task CallEffort_WinsOverTheConfiguredDefault()
    {
        var (service, handler) = InlineService(new AiUtilityOptions { Effort = "low" });

        await service.ExecuteAsync("system", "user", Call("o4-mini", effort: "Medium"));

        Body(handler).GetProperty("reasoning_effort").GetString().ShouldBe("medium");
    }

    [Fact]
    public async Task ModelThatTakesNoEffort_NeverReceivesOne()
    {
        var (service, handler) = InlineService(new AiUtilityOptions { Effort = "high" });

        await service.ExecuteAsync("system", "user", Call("gpt-4.1-mini", effort: "high"));

        AssertNoReasoningFields(Body(handler));
    }

    [Fact]
    public async Task UnknownCallEffort_IsIgnored_TheCallSucceedsWithoutOne()
    {
        var logger = new Mock<ILogger<AiUtilityService>>();
        logger.Setup(l => l.IsEnabled(It.IsAny<LogLevel>())).Returns(true);
        var (service, handler) = InlineService(new AiUtilityOptions(), logger.Object);

        var result = await service.ExecuteAsync("system", "user", Call("o4-mini", effort: "turbo"));

        result.ShouldBe("answer");
        AssertNoReasoningFields(Body(handler));
        logger.Verify(l => l.Log(LogLevel.Warning, It.IsAny<EventId>(),
            It.Is<It.IsAnyType>((v, _) => v != null && v.ToString()!.Contains("turbo")), It.IsAny<Exception?>(),
            It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
    }

    // ------------------------------------------------------------------
    // 原生 Anthropic（经工厂拿到的客户端，与生产同一条装配路径）
    // ------------------------------------------------------------------

    [Fact]
    public async Task NativeAnthropic_CallEffort_BecomesAdaptiveThinkingWithThatEffort()
    {
        var (client, handler) = Infrastructure.AnthropicWireHarness.CreateClient("claude-sonnet-5-5");
        _factory.Setup(f => f.GetChatClient(It.IsAny<string?>(), It.IsAny<string?>())).Returns(client);
        var service = new AiUtilityService(_factory.Object, Options(new AiUtilityOptions { MaxTokens = 2000 }));

        await service.ExecuteAsync("system", "user", new AiUtilityCallOptions { Effort = "high" });

        using var doc = JsonDocument.Parse(handler.LastRequestBody.ShouldNotBeNull());
        doc.RootElement.GetProperty("thinking").GetProperty("type").GetString().ShouldBe("adaptive");
        doc.RootElement.GetProperty("output_config").GetProperty("effort").GetString().ShouldBe("high");
    }

    [Fact]
    public async Task NativeAnthropic_NoEffort_SendsNoThinking()
    {
        var (client, handler) = Infrastructure.AnthropicWireHarness.CreateClient("claude-sonnet-5-5");
        _factory.Setup(f => f.GetChatClient(It.IsAny<string?>(), It.IsAny<string?>())).Returns(client);
        var service = new AiUtilityService(_factory.Object, Options(new AiUtilityOptions { MaxTokens = 2000 }));

        await service.ExecuteAsync("system", "user");

        using var doc = JsonDocument.Parse(handler.LastRequestBody.ShouldNotBeNull());
        doc.RootElement.TryGetProperty("thinking", out _).ShouldBeFalse();
        doc.RootElement.TryGetProperty("output_config", out _).ShouldBeFalse();
    }

    // ------------------------------------------------------------------
    // 推理上下文：有强度时只在这次请求里改，没有强度时一个字都不动
    // ------------------------------------------------------------------

    [Fact]
    public async Task ThinkingContext_WithoutEffort_IsLeftAsTheCallerHadIt_WithEffort_IsSetThenRestored()
    {
        var outer = new ThinkingRequestContext { Thinking = new ThinkingOptions { Effort = ReasoningEffort.Medium }, ProviderName = "outer" };
        var seen = new List<ThinkingRequestContext?>();
        var client = new Mock<IChatClient>();
        client
            .Setup(c => c.GetResponseAsync(It.IsAny<IEnumerable<ChatMessage>>(), It.IsAny<ChatOptions?>(), It.IsAny<CancellationToken>()))
            .Callback(() => seen.Add(ThinkingRequestPolicy.RequestContext.Value))
            .ReturnsAsync(new ChatResponse(new ChatMessage(ChatRole.Assistant, "ok")));
        _factory.Setup(f => f.GetChatClient(It.IsAny<string?>(), It.IsAny<string?>())).Returns(client.Object);
        var service = new AiUtilityService(_factory.Object, Options(new AiUtilityOptions()));

        ThinkingRequestPolicy.RequestContext.Value = outer;
        try
        {
            await service.ExecuteAsync("system", "user");
            await service.ExecuteAsync("system", "user", new AiUtilityCallOptions { Effort = "max" });

            ThinkingRequestPolicy.RequestContext.Value.ShouldBeSameAs(outer);
        }
        finally
        {
            ThinkingRequestPolicy.RequestContext.Value = null;
        }

        seen.Count.ShouldBe(2);
        seen[0].ShouldBeSameAs(outer);
        seen[1].ShouldNotBeNull().Thinking.Effort.ShouldBe(ReasoningEffort.Max);
    }

    // ------------------------------------------------------------------
    // helpers
    // ------------------------------------------------------------------

    private static AiUtilityCallOptions Call(string model, string? effort = null) => new()
    {
        Effort = effort,
        Provider = new AiUtilityInlineProvider { BaseUrl = "https://vendor.example.net/v1", ApiKey = "sk-inline", DefaultModel = model }
    };

    private static IOptionsMonitor<AiUtilityOptions> Options(AiUtilityOptions value)
        => Mock.Of<IOptionsMonitor<AiUtilityOptions>>(o => o.CurrentValue == value);

    private (AiUtilityService Service, RecordingHandler Handler) InlineService(AiUtilityOptions defaults, ILogger<AiUtilityService>? logger = null)
    {
        var handler = new RecordingHandler();
        var services = new ServiceCollection();
        services.AddHttpClient(AiUtilityHttpClientNames.Inline).ConfigurePrimaryHttpMessageHandler(() => handler);
        var httpClientFactory = services.BuildServiceProvider().GetRequiredService<IHttpClientFactory>();
        var openAi = new OpenAIChatClientProvider(httpClientFactory, NullLogger<OpenAIChatClientProvider>.Instance);
        return (new AiUtilityService(_factory.Object, Options(defaults), logger, [openAi]), handler);
    }

    private static JsonElement Body(RecordingHandler handler)
        => JsonDocument.Parse(handler.Bodies.ShouldHaveSingleItem()).RootElement.Clone();

    private static void AssertNoReasoningFields(JsonElement body)
    {
        foreach (var field in ThinkingPayload.FieldNames)
        {
            body.TryGetProperty(field, out _).ShouldBeFalse($"the request must carry no '{field}'");
        }
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public List<string> Bodies { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Bodies.Add(request.Content == null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken));

            const string completion = """
                {"id":"chatcmpl-1","object":"chat.completion","created":0,"model":"m",
                 "choices":[{"index":0,"message":{"role":"assistant","content":"answer"},"finish_reason":"stop"}]}
                """;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(completion, Encoding.UTF8, "application/json")
            };
        }
    }
}
