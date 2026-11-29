using System.Net;
using System.Text;

namespace Tnzi.AI.Tests;

/// <summary>
/// AiUtilityService 单元测试
/// </summary>
public class AiUtilityServiceTests
{
    private readonly Mock<IChatClientFactory> _mockFactory;
    private readonly Mock<IChatClient> _mockChatClient;
    private readonly Mock<IOptionsMonitor<AiUtilityOptions>> _mockOptions;

    public AiUtilityServiceTests()
    {
        _mockFactory = new Mock<IChatClientFactory>();
        _mockChatClient = new Mock<IChatClient>();
        _mockOptions = new Mock<IOptionsMonitor<AiUtilityOptions>>();

        _mockOptions.Setup(x => x.CurrentValue).Returns(new AiUtilityOptions
        {
            MaxTokens = 100,
            Temperature = 0.3
        });

        _mockFactory
            .Setup(x => x.GetChatClient(It.IsAny<string?>(), It.IsAny<string?>()))
            .Returns(_mockChatClient.Object);
    }

    [Fact]
    public async Task ExecuteAsync_WithValidInput_ReturnsResponse()
    {
        _mockChatClient
            .Setup(x => x.GetResponseAsync(
                It.IsAny<IEnumerable<ChatMessage>>(),
                It.IsAny<ChatOptions?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChatResponse(new ChatMessage(ChatRole.Assistant, "Test Title")));

        var service = new AiUtilityService(_mockFactory.Object, _mockOptions.Object);

        var result = await service.ExecuteAsync("You are a title generator.", "Generate a title for my article.");

        result.ShouldBe("Test Title");
    }

    [Fact]
    public async Task ExecuteAsync_WithCallOptions_UsesModelOverride()
    {
        _mockChatClient
            .Setup(x => x.GetResponseAsync(
                It.IsAny<IEnumerable<ChatMessage>>(),
                It.IsAny<ChatOptions?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChatResponse(new ChatMessage(ChatRole.Assistant, "response")));

        var service = new AiUtilityService(_mockFactory.Object, _mockOptions.Object);

        await service.ExecuteAsync(
            "System prompt",
            "User message",
            new AiUtilityCallOptions { Model = "gpt-4.1-mini" });

        _mockFactory.Verify(
            x => x.GetChatClient(null, "gpt-4.1-mini"),
            Times.Once);
    }

    [Fact]
    public async Task ExecuteAsync_WhenChatClientReturnsEmpty_ReturnsNull()
    {
        _mockChatClient
            .Setup(x => x.GetResponseAsync(
                It.IsAny<IEnumerable<ChatMessage>>(),
                It.IsAny<ChatOptions?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChatResponse(new ChatMessage(ChatRole.Assistant, "")));

        var service = new AiUtilityService(_mockFactory.Object, _mockOptions.Object);

        var result = await service.ExecuteAsync("System prompt", "User message");

        result.ShouldBeNull();
    }

    [Fact]
    public async Task ExecuteAsync_WhenExceptionThrown_ReturnsNull()
    {
        _mockChatClient
            .Setup(x => x.GetResponseAsync(
                It.IsAny<IEnumerable<ChatMessage>>(),
                It.IsAny<ChatOptions?>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("Connection failed"));

        var service = new AiUtilityService(_mockFactory.Object, _mockOptions.Object);

        var result = await service.ExecuteAsync("System prompt", "User message");

        result.ShouldBeNull();
    }

    [Fact]
    public async Task ExecuteAsync_WhenCallerCancels_Rethrows()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        _mockChatClient
            .Setup(x => x.GetResponseAsync(
                It.IsAny<IEnumerable<ChatMessage>>(),
                It.IsAny<ChatOptions?>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new OperationCanceledException(cts.Token));

        var service = new AiUtilityService(_mockFactory.Object, _mockOptions.Object);

        await Should.ThrowAsync<OperationCanceledException>(
            () => service.ExecuteAsync("System prompt", "User message", cancellationToken: cts.Token));
    }

    /// <summary>
    /// 超时（HttpClient.Timeout、弹性管线的超时）抛的也是 <see cref="OperationCanceledException"/>，但调用方没有取消：
    /// 那是一次失败，契约是返回 null，与核心实现、自带提供商分支一致。
    /// </summary>
    [Fact]
    public async Task ExecuteAsync_TimeoutWithoutCallerCancellation_ReturnsNull()
    {
        _mockChatClient
            .Setup(x => x.GetResponseAsync(
                It.IsAny<IEnumerable<ChatMessage>>(),
                It.IsAny<ChatOptions?>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout of 100 seconds elapsing."));

        var service = new AiUtilityService(_mockFactory.Object, _mockOptions.Object);

        var result = await service.ExecuteAsync("System prompt", "User message", cancellationToken: CancellationToken.None);

        result.ShouldBeNull();
    }

    // ------------------------------------------------------------------
    // 调用方自带提供商（AiUtilityCallOptions.Provider）
    // ------------------------------------------------------------------

    private const string InlineKey = "sk-inline-secret-0123456789";

    private static AiUtilityInlineProvider Inline(string baseUrl = "https://vendor.example.net/v1", string apiKey = InlineKey, string? defaultModel = "vendor-model")
        => new() { BaseUrl = baseUrl, ApiKey = apiKey, DefaultModel = defaultModel };

    [Fact]
    public async Task Inline_RealOpenAiProvider_SendsToSuppliedBaseUrlWithSuppliedKeyAndModel()
    {
        // 走真实的 OpenAIChatClientProvider + SDK，只把最底层的 HTTP 换成录制器：
        // 断言的是线上真正发出去的请求，而不是「某个 mock 被以某些参数调用过」。
        var handler = new RecordingHandler();
        var services = new ServiceCollection();
        // 自带提供商必须走核心的 Inline 客户端（无 HttpClient 超时、无 Polly 管线）。
        // 回退管线是配置提供商之外所有端点共用的熔断器，自带提供商不该与它们共用 —— 走到它就当场失败。
        services.AddHttpClient(AiUtilityHttpClientNames.Inline).ConfigurePrimaryHttpMessageHandler(() => handler);
        services.AddHttpClient(ResilientHttpClientNames.Fallback)
            .ConfigurePrimaryHttpMessageHandler(() => new ThrowingHandler("inline provider must not use the resilient client"));
        var httpClientFactory = services.BuildServiceProvider().GetRequiredService<IHttpClientFactory>();
        var openAi = new OpenAIChatClientProvider(httpClientFactory, NullLogger<OpenAIChatClientProvider>.Instance);

        var service = new AiUtilityService(_mockFactory.Object, _mockOptions.Object, chatClientProviders: [openAi]);

        var result = await service.ExecuteAsync("System prompt", "User message", new AiUtilityCallOptions { Provider = Inline() });

        result.ShouldBe("inline answer");
        var request = handler.Requests.ShouldHaveSingleItem();
        request.Uri.ToString().ShouldBe("https://vendor.example.net/v1/chat/completions");
        request.Authorization.ShouldBe("Bearer " + InlineKey);
        using var body = JsonDocument.Parse(request.Body);
        body.RootElement.GetProperty("model").GetString().ShouldBe("vendor-model");
        _mockFactory.Verify(x => x.GetChatClient(It.IsAny<string?>(), It.IsAny<string?>()), Times.Never);
    }

    [Fact]
    public async Task Inline_CallModelOverridesInlineDefaultModel_AndUtilityDefaultsApply()
    {
        var (provider, captured) = RecordingProvider();
        ChatOptions? sentOptions = null;
        _mockChatClient
            .Setup(x => x.GetResponseAsync(It.IsAny<IEnumerable<ChatMessage>>(), It.IsAny<ChatOptions?>(), It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<ChatMessage>, ChatOptions?, CancellationToken>((_, o, _) => sentOptions = o)
            .ReturnsAsync(new ChatResponse(new ChatMessage(ChatRole.Assistant, "ok")));

        var service = new AiUtilityService(_mockFactory.Object, _mockOptions.Object, chatClientProviders: [provider.Object]);

        await service.ExecuteAsync("System prompt", "User message", new AiUtilityCallOptions { Model = "vendor-large", Provider = Inline() });

        var (options, model) = captured.ShouldHaveSingleItem();
        model.ShouldBe("vendor-large");
        options.BaseUrl.ShouldBe("https://vendor.example.net/v1");
        options.ApiKey.ShouldBe(InlineKey);
        sentOptions!.MaxOutputTokens.ShouldBe(100);
    }

    [Fact]
    public async Task Inline_PassesTimeoutAndTheInlineClientName_ToTheProvider()
    {
        var (provider, captured) = RecordingProvider();
        _mockChatClient
            .Setup(x => x.GetResponseAsync(It.IsAny<IEnumerable<ChatMessage>>(), It.IsAny<ChatOptions?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChatResponse(new ChatMessage(ChatRole.Assistant, "ok")));
        var service = new AiUtilityService(_mockFactory.Object, _mockOptions.Object, chatClientProviders: [provider.Object]);
        var inline = new AiUtilityInlineProvider { BaseUrl = "https://vendor.example.net/v1", ApiKey = InlineKey, DefaultModel = "vendor-model", TimeoutSeconds = 300 };

        await service.ExecuteAsync("System prompt", "User message", new AiUtilityCallOptions { Provider = inline });

        var (options, _) = captured.ShouldHaveSingleItem();
        options.TimeoutSeconds.ShouldBe(300);
        options.HttpClientName.ShouldBe(AiUtilityHttpClientNames.Inline);
    }

    [Theory]
    [InlineData("", InlineKey, "vendor-model")]
    [InlineData("ftp://vendor.example.net/v1", InlineKey, "vendor-model")]
    [InlineData(InlineKey, InlineKey, "vendor-model")]
    [InlineData("https://vendor.example.net/v1", "  ", "vendor-model")]
    [InlineData("https://vendor.example.net/v1", InlineKey, null)]
    public async Task Inline_Invalid_ReturnsNullWithWarning_NoClientBuilt_KeyNotLogged(string baseUrl, string apiKey, string? defaultModel)
    {
        var (provider, captured) = RecordingProvider();
        var logger = new CapturingLogger();
        var service = new AiUtilityService(_mockFactory.Object, _mockOptions.Object, logger, [provider.Object]);

        var result = await service.ExecuteAsync("System prompt", "User message",
            new AiUtilityCallOptions { Provider = Inline(baseUrl, apiKey, defaultModel) });

        result.ShouldBeNull();
        captured.ShouldBeEmpty();
        logger.Entries.ShouldContain(e => e.Level == LogLevel.Warning);
        logger.AssertNeverContains(InlineKey);
    }

    [Fact]
    public async Task Inline_FailureMessageEchoingTheKey_IsRedactedInLogs()
    {
        var (provider, _) = RecordingProvider();
        _mockChatClient
            .Setup(x => x.GetResponseAsync(It.IsAny<IEnumerable<ChatMessage>>(), It.IsAny<ChatOptions?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException($"HTTP 401: Incorrect API key provided: {InlineKey}"));
        var logger = new CapturingLogger();
        var service = new AiUtilityService(_mockFactory.Object, _mockOptions.Object, logger, [provider.Object]);

        var result = await service.ExecuteAsync("System prompt", "User message", new AiUtilityCallOptions { Provider = Inline() });

        result.ShouldBeNull();
        logger.Entries.ShouldContain(e => e.Level == LogLevel.Warning && e.Message.Contains("inline:vendor.example.net") && e.Message.Contains("***"));
        logger.AssertNeverContains(InlineKey);
    }

    [Fact]
    public async Task Inline_NoOpenAiCompatibleProviderRegistered_ReturnsNullWithWarning()
    {
        var logger = new CapturingLogger();
        var service = new AiUtilityService(_mockFactory.Object, _mockOptions.Object, logger);

        var result = await service.ExecuteAsync("System prompt", "User message", new AiUtilityCallOptions { Provider = Inline() });

        result.ShouldBeNull();
        logger.Entries.ShouldContain(e => e.Level == LogLevel.Warning);
        _mockFactory.Verify(x => x.GetChatClient(It.IsAny<string?>(), It.IsAny<string?>()), Times.Never);
    }

    /// <summary>名为 OpenAI 的 provider 替身：记下每次建客户端时的选项与模型，返回共用的 mock 客户端。</summary>
    private (Mock<IChatClientProvider> Provider, List<(ProviderOptions Options, string Model)> Captured) RecordingProvider()
    {
        var captured = new List<(ProviderOptions, string)>();
        var provider = new Mock<IChatClientProvider>();
        provider.SetupGet(p => p.ProviderName).Returns("OpenAI");
        provider
            .Setup(p => p.CreateChatClient(It.IsAny<ProviderOptions>(), It.IsAny<string>()))
            .Callback<ProviderOptions, string>((o, m) => captured.Add((o, m)))
            .Returns(_mockChatClient.Object);
        return (provider, captured);
    }

    private sealed record CapturedRequest(Uri Uri, string? Authorization, string Body);

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public List<CapturedRequest> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(new CapturedRequest(
                request.RequestUri!,
                request.Headers.Authorization?.ToString(),
                request.Content == null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken)));

            const string completion = """
                {"id":"chatcmpl-1","object":"chat.completion","created":0,"model":"vendor-model",
                 "choices":[{"index":0,"message":{"role":"assistant","content":"inline answer"},"finish_reason":"stop"}]}
                """;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(completion, Encoding.UTF8, "application/json")
            };
        }
    }

    private sealed class ThrowingHandler(string reason) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => throw new InvalidOperationException(reason);
    }

    private sealed record LogEntry(LogLevel Level, string Message, string? Exception);

    /// <summary>记下每一条日志的渲染文本与异常全文 —— 断言密钥不在任何一处。</summary>
    private sealed class CapturingLogger : ILogger<AiUtilityService>
    {
        public List<LogEntry> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Entries.Add(new LogEntry(logLevel, formatter(state, exception), exception?.ToString()));

        public void AssertNeverContains(string secret)
        {
            foreach (var entry in Entries)
            {
                entry.Message.ShouldNotContain(secret);
                (entry.Exception ?? string.Empty).ShouldNotContain(secret);
            }
        }
    }

    [Fact]
    public async Task ExecuteForResponseAsync_ReportsFinishReasonUsageProviderAndModel()
    {
        _mockChatClient
            .Setup(x => x.GetResponseAsync(It.IsAny<IEnumerable<ChatMessage>>(), It.IsAny<ChatOptions?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChatResponse(new ChatMessage(ChatRole.Assistant, "  Kyoto Trip "))
            {
                FinishReason = ChatFinishReason.Length,
                ModelId = "mini-2026",
                Usage = new UsageDetails { InputTokenCount = 120, OutputTokenCount = 8, CachedInputTokenCount = 20 }
            });
        var aiOptions = new Mock<IOptionsMonitor<AIOptions>>();
        aiOptions.Setup(x => x.CurrentValue).Returns(new AIOptions { DefaultProvider = "Main" });

        var service = new AiUtilityService(_mockFactory.Object, _mockOptions.Object, aiOptions: aiOptions.Object);
        var response = await service.ExecuteForResponseAsync("system", "user");

        response.ShouldNotBeNull();
        response.Text.ShouldBe("Kyoto Trip");
        response.FinishReason.ShouldBe(AiUtilityFinishReason.Length, "a cut answer must be told apart from a finished one");
        response.Provider.ShouldBe("Main");
        response.Model.ShouldBe("mini-2026");
        response.InputTokens.ShouldBe(120);
        response.OutputTokens.ShouldBe(8);
        response.CachedInputTokens.ShouldBe(20);
    }

    [Fact]
    public async Task ExecuteForResponseAsync_ToolCallInTheAnswer_IsReportedAsToolCalls_EvenWhenTheProviderSaysStop()
    {
        var message = new ChatMessage(ChatRole.Assistant, [new FunctionCallContent("c1", "search")]);
        _mockChatClient
            .Setup(x => x.GetResponseAsync(It.IsAny<IEnumerable<ChatMessage>>(), It.IsAny<ChatOptions?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChatResponse(message) { FinishReason = ChatFinishReason.Stop });

        var service = new AiUtilityService(_mockFactory.Object, _mockOptions.Object);

        var response = await service.ExecuteForResponseAsync("system", "user");

        response!.FinishReason.ShouldBe(AiUtilityFinishReason.ToolCalls);
        (await service.ExecuteAsync("system", "user")).ShouldBeNull("ExecuteAsync still answers null for an answer without text");
    }

    // ------------------------------------------------------------------
    // ExecuteWithImagesAsync —— 与核心实现同一契约
    // ------------------------------------------------------------------

    private static readonly byte[] PngBytes = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4];
    private static readonly byte[] LargeImageBytes = Enumerable.Range(0, 3000).Select(i => (byte)(i * 7 % 251)).ToArray();

    [Fact]
    public void SupportsImageInput_IsTrue()
    {
        new AiUtilityService(_mockFactory.Object, _mockOptions.Object).SupportsImageInput.ShouldBeTrue();
    }

    [Fact]
    public async Task ExecuteWithImagesAsync_SendsOneUserMessage_TextThenDataContentPerImage_AndReportsUsage()
    {
        List<ChatMessage>? sent = null;
        _mockChatClient
            .Setup(x => x.GetResponseAsync(It.IsAny<IEnumerable<ChatMessage>>(), It.IsAny<ChatOptions?>(), It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<ChatMessage>, ChatOptions?, CancellationToken>((m, _, _) => sent = m.ToList())
            .ReturnsAsync(new ChatResponse(new ChatMessage(ChatRole.Assistant, "Jane Doe"))
            {
                FinishReason = ChatFinishReason.Stop,
                Usage = new UsageDetails { InputTokenCount = 1600, OutputTokenCount = 4 }
            });
        var service = new AiUtilityService(_mockFactory.Object, _mockOptions.Object);

        var response = await service.ExecuteWithImagesAsync("Extract the people.", "Who is named here?",
            [AiUtilityImage.Png(PngBytes), new AiUtilityImage(PngBytes, "Image/JPEG")]);

        response!.Text.ShouldBe("Jane Doe");
        response.FinishReason.ShouldBe(AiUtilityFinishReason.Stop);
        response.InputTokens.ShouldBe(1600);

        sent.ShouldNotBeNull();
        sent.Count.ShouldBe(2);
        sent[0].Role.ShouldBe(ChatRole.System);
        sent[0].Text.ShouldBe("Extract the people.");
        sent[1].Role.ShouldBe(ChatRole.User);
        sent[1].Contents.Count.ShouldBe(3);
        sent[1].Contents[0].ShouldBeOfType<TextContent>().Text.ShouldBe("Who is named here?");
        var png = sent[1].Contents[1].ShouldBeOfType<DataContent>();
        png.MediaType.ShouldBe("image/png");
        png.Data.ToArray().ShouldBe(PngBytes);
        sent[1].Contents[2].ShouldBeOfType<DataContent>().MediaType.ShouldBe("image/jpeg");
    }

    [Fact]
    public async Task ExecuteWithImagesAsync_InvalidImages_Throw_WithoutCallingTheModel()
    {
        var service = new AiUtilityService(_mockFactory.Object, _mockOptions.Object);

        await Should.ThrowAsync<ArgumentException>(() => service.ExecuteWithImagesAsync("system", "user", []));
        await Should.ThrowAsync<ArgumentException>(() =>
            service.ExecuteWithImagesAsync("system", "user", [new AiUtilityImage(PngBytes, "image/tiff")]));
        _mockFactory.Verify(x => x.GetChatClient(It.IsAny<string?>(), It.IsAny<string?>()), Times.Never);
    }

    [Fact]
    public async Task ExecuteWithImagesAsync_FailureEchoingTheImage_IsRedactedInLogs()
    {
        var base64 = Convert.ToBase64String(LargeImageBytes);
        _mockChatClient
            .Setup(x => x.GetResponseAsync(It.IsAny<IEnumerable<ChatMessage>>(), It.IsAny<ChatOptions?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException($"HTTP 400: bad image data:image/png;base64,{base64}"));
        var logger = new CapturingLogger();
        var service = new AiUtilityService(_mockFactory.Object, _mockOptions.Object, logger);

        var result = await service.ExecuteWithImagesAsync("system", "user", [AiUtilityImage.Png(LargeImageBytes)]);

        result.ShouldBeNull();
        logger.Entries.ShouldContain(e => e.Level == LogLevel.Warning && e.Message.Contains("<redacted base64>"));
        logger.AssertNeverContains(base64[..64]);
    }

    [Fact]
    public async Task ExecuteWithImagesAsync_InlineFailureEchoingKeyAndImage_IsRedactedInLogs()
    {
        var base64 = Convert.ToBase64String(LargeImageBytes);
        var (provider, _) = RecordingProvider();
        _mockChatClient
            .Setup(x => x.GetResponseAsync(It.IsAny<IEnumerable<ChatMessage>>(), It.IsAny<ChatOptions?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException($"HTTP 400: key {InlineKey} image {base64}"));
        var logger = new CapturingLogger();
        var service = new AiUtilityService(_mockFactory.Object, _mockOptions.Object, logger, [provider.Object]);

        var result = await service.ExecuteWithImagesAsync("system", "user", [AiUtilityImage.Png(LargeImageBytes)],
            new AiUtilityCallOptions { Provider = Inline() });

        result.ShouldBeNull();
        logger.AssertNeverContains(InlineKey);
        logger.AssertNeverContains(base64[..64]);
    }

    /// <summary>
    /// 线路级：经真实的 OpenAIChatClientProvider + SDK 发出去的请求体，用户消息是 text 部件加 image_url 数据 URL 部件 ——
    /// 与核心实现发的形状相同，所以加载 Tnzi.AI 不改变自带提供商（例如 Anthropic 的 OpenAI 兼容端点）收到的请求。
    /// </summary>
    [Fact]
    public async Task ExecuteWithImagesAsync_InlineRealOpenAiProvider_SendsImageUrlDataUrlParts()
    {
        var handler = new RecordingHandler();
        var services = new ServiceCollection();
        services.AddHttpClient(AiUtilityHttpClientNames.Inline).ConfigurePrimaryHttpMessageHandler(() => handler);
        var httpClientFactory = services.BuildServiceProvider().GetRequiredService<IHttpClientFactory>();
        var openAi = new OpenAIChatClientProvider(httpClientFactory, NullLogger<OpenAIChatClientProvider>.Instance);
        var service = new AiUtilityService(_mockFactory.Object, _mockOptions.Object, chatClientProviders: [openAi]);

        var response = await service.ExecuteWithImagesAsync("System prompt", "Who is named here?", [AiUtilityImage.Png(PngBytes)],
            new AiUtilityCallOptions { Provider = Inline(baseUrl: "https://api.anthropic.com/v1", defaultModel: "claude-haiku-5-5") });

        response!.Text.ShouldBe("inline answer");
        response.FinishReason.ShouldBe(AiUtilityFinishReason.Stop);
        var request = handler.Requests.ShouldHaveSingleItem();
        request.Uri.ToString().ShouldBe("https://api.anthropic.com/v1/chat/completions");
        using var body = JsonDocument.Parse(request.Body);
        var user = body.RootElement.GetProperty("messages").EnumerateArray()
            .Single(m => m.GetProperty("role").GetString() == "user");
        var parts = user.GetProperty("content");
        parts.GetArrayLength().ShouldBe(2);
        parts[0].GetProperty("type").GetString().ShouldBe("text");
        parts[0].GetProperty("text").GetString().ShouldBe("Who is named here?");
        parts[1].GetProperty("type").GetString().ShouldBe("image_url");
        parts[1].GetProperty("image_url").GetProperty("url").GetString()
            .ShouldBe("data:image/png;base64," + Convert.ToBase64String(PngBytes));
    }

    /// <summary>线路级：原生 Anthropic 提供商把图片发成 base64 <c>image</c> 块，排在文本之后。</summary>
    [Fact]
    public async Task ExecuteWithImagesAsync_NativeAnthropicProvider_SendsBase64ImageBlocks()
    {
        var (client, handler) = Infrastructure.AnthropicWireHarness.CreateClient("claude-haiku-5-5");
        _mockFactory.Setup(f => f.GetChatClient(It.IsAny<string?>(), It.IsAny<string?>())).Returns(client);
        var service = new AiUtilityService(_mockFactory.Object, _mockOptions.Object);

        var response = await service.ExecuteWithImagesAsync("Extract the people.", "Who is named here?", [AiUtilityImage.Png(PngBytes)]);

        response!.Text.ShouldBe("ok");
        response.FinishReason.ShouldBe(AiUtilityFinishReason.Stop);
        response.InputTokens.ShouldBe(1);
        using var body = JsonDocument.Parse(handler.LastRequestBody.ShouldNotBeNull());
        var content = body.RootElement.GetProperty("messages")[0].GetProperty("content");
        content[0].GetProperty("type").GetString().ShouldBe("text");
        content[1].GetProperty("type").GetString().ShouldBe("image");
        var source = content[1].GetProperty("source");
        source.GetProperty("type").GetString().ShouldBe("base64");
        source.GetProperty("media_type").GetString().ShouldBe("image/png");
        source.GetProperty("data").GetString().ShouldBe(Convert.ToBase64String(PngBytes));
    }
}
