
using Anthropic.Models.Messages;
using MeaiReasoningEffort = Microsoft.Extensions.AI.ReasoningEffort;

namespace Tnzi.AI.Tests.Infrastructure;

/// <summary>
/// AnthropicThinkingChatClient 单元测试。
/// 断言的是 SDK 适配器真正读取的两条通道（<see cref="ChatOptions.Reasoning"/> /
/// <see cref="ChatOptions.RawRepresentationFactory"/>），而不是 AdditionalProperties 里没人读的键；
/// 真正到线路的证据见 <see cref="AnthropicThinkingWireTests"/>。
/// </summary>
public class AnthropicThinkingChatClientTests : IDisposable
{
    private readonly Mock<IChatClient> _innerClient = new();

    public AnthropicThinkingChatClientTests()
    {
        // 确保每个测试开始时 AsyncLocal 是干净的
        ThinkingRequestPolicy.RequestContext.Value = null;

        _innerClient.Setup(c => c.GetResponseAsync(
                It.IsAny<IEnumerable<ChatMessage>>(),
                It.IsAny<ChatOptions?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChatResponse([]));

        _innerClient.Setup(c => c.GetStreamingResponseAsync(
                It.IsAny<IEnumerable<ChatMessage>>(),
                It.IsAny<ChatOptions?>(),
                It.IsAny<CancellationToken>()))
            .Returns(CreateAsyncEnumerable([CreateUpdate("ok")]));
    }

    public void Dispose()
    {
        ThinkingRequestPolicy.RequestContext.Value = null;
    }

    [Fact]
    public async Task GetResponseAsync_NoThinkingContext_PassesOptionsUnchanged()
    {
        var client = new AnthropicThinkingChatClient(_innerClient.Object, adaptiveThinking: false);
        var originalOptions = new ChatOptions { MaxOutputTokens = 500 };

        await client.GetResponseAsync([], originalOptions);

        _innerClient.Verify(c => c.GetResponseAsync(
            It.IsAny<IEnumerable<ChatMessage>>(),
            It.Is<ChatOptions?>(o => o == originalOptions),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData("claude-sonnet-4-5")]
    [InlineData("claude-sonnet-5-5")]
    public async Task GetResponseAsync_SamplingParameters_AreDroppedForEveryModel(string model)
    {
        // API 版本 2026-10-21 对任何型号的采样参数都答 400；适配器自己也忽略它们，
        // 所以这里在装饰器这一层断言，线路测试证明不了装饰器有没有去掉
        _innerClient.Setup(c => c.GetService(typeof(ChatClientMetadata), null))
            .Returns(new ChatClientMetadata("Anthropic", null, model));
        var client = new AnthropicThinkingChatClient(_innerClient.Object, adaptiveThinking: false);
        var originalOptions = new ChatOptions { Temperature = 0.7f, TopP = 0.9f, TopK = 40, MaxOutputTokens = 500 };
        ChatOptions? sent = null;
        _innerClient.Setup(c => c.GetResponseAsync(It.IsAny<IEnumerable<ChatMessage>>(), It.IsAny<ChatOptions?>(), It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<ChatMessage>, ChatOptions?, CancellationToken>((_, o, _) => sent = o)
            .ReturnsAsync(new ChatResponse(new ChatMessage(ChatRole.Assistant, "ok")));

        await client.GetResponseAsync([], originalOptions);

        sent.ShouldNotBeNull();
        sent.Temperature.ShouldBeNull();
        sent.TopP.ShouldBeNull();
        sent.TopK.ShouldBeNull();
        sent.MaxOutputTokens.ShouldBe(500);
        originalOptions.Temperature.ShouldBe(0.7f);
    }

    [Fact]
    public async Task GetResponseAsync_WithThinkingContext_SetsChatOptionsReasoning()
    {
        ThinkingRequestPolicy.RequestContext.Value = new ThinkingRequestContext
        {
            Thinking = new ThinkingOptions { Effort = ReasoningEffort.High },
            ProviderName = "Anthropic"
        };

        var client = new AnthropicThinkingChatClient(_innerClient.Object, adaptiveThinking: false);
        ChatOptions? capturedOptions = null;

        _innerClient.Setup(c => c.GetResponseAsync(
                It.IsAny<IEnumerable<ChatMessage>>(),
                It.IsAny<ChatOptions?>(),
                It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<ChatMessage>, ChatOptions?, CancellationToken>((_, opts, _) => capturedOptions = opts)
            .ReturnsAsync(new ChatResponse([]));

        await client.GetResponseAsync([], new ChatOptions());

        capturedOptions.ShouldNotBeNull();
        capturedOptions.Reasoning.ShouldNotBeNull();
        capturedOptions.Reasoning.Effort.ShouldBe(MeaiReasoningEffort.High);
        // the dead key must be gone - the adapter never read it
        capturedOptions.AdditionalProperties?.ContainsKey("thinking").ShouldNotBe(true);
        capturedOptions.RawRepresentationFactory.ShouldBeNull();
    }

    [Fact]
    public async Task GetResponseAsync_EffortNone_PassesOptionsUnchanged()
    {
        ThinkingRequestPolicy.RequestContext.Value = new ThinkingRequestContext
        {
            Thinking = new ThinkingOptions { Effort = ReasoningEffort.None },
            ProviderName = "Anthropic"
        };

        var client = new AnthropicThinkingChatClient(_innerClient.Object, adaptiveThinking: false);
        var originalOptions = new ChatOptions();

        await client.GetResponseAsync([], originalOptions);

        _innerClient.Verify(c => c.GetResponseAsync(
            It.IsAny<IEnumerable<ChatMessage>>(),
            It.Is<ChatOptions?>(o => o == originalOptions),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(ReasoningEffort.Low, MeaiReasoningEffort.Low)]
    [InlineData(ReasoningEffort.Medium, MeaiReasoningEffort.Medium)]
    [InlineData(ReasoningEffort.High, MeaiReasoningEffort.High)]
    [InlineData(ReasoningEffort.Max, MeaiReasoningEffort.ExtraHigh)]
    public async Task GetResponseAsync_EffortMapping_CorrectValues(ReasoningEffort effort, MeaiReasoningEffort expected)
    {
        ThinkingRequestPolicy.RequestContext.Value = new ThinkingRequestContext
        {
            Thinking = new ThinkingOptions { Effort = effort },
            ProviderName = "Anthropic"
        };

        var client = new AnthropicThinkingChatClient(_innerClient.Object, adaptiveThinking: false);
        ChatOptions? capturedOptions = null;

        _innerClient.Setup(c => c.GetResponseAsync(
                It.IsAny<IEnumerable<ChatMessage>>(),
                It.IsAny<ChatOptions?>(),
                It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<ChatMessage>, ChatOptions?, CancellationToken>((_, opts, _) => capturedOptions = opts)
            .ReturnsAsync(new ChatResponse([]));

        await client.GetResponseAsync([], new ChatOptions());

        capturedOptions.ShouldNotBeNull();
        capturedOptions.Reasoning!.Effort.ShouldBe(expected);
    }

    [Fact]
    public async Task GetResponseAsync_ExplicitBudgetTokens_UsesRawRepresentationFactory()
    {
        ThinkingRequestPolicy.RequestContext.Value = new ThinkingRequestContext
        {
            Thinking = new ThinkingOptions { Effort = ReasoningEffort.Low, BudgetTokens = 5000 },
            ProviderName = "Anthropic"
        };

        var client = new AnthropicThinkingChatClient(_innerClient.Object, adaptiveThinking: false);
        ChatOptions? capturedOptions = null;

        _innerClient.Setup(c => c.GetResponseAsync(
                It.IsAny<IEnumerable<ChatMessage>>(),
                It.IsAny<ChatOptions?>(),
                It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<ChatMessage>, ChatOptions?, CancellationToken>((_, opts, _) => capturedOptions = opts)
            .ReturnsAsync(new ChatResponse([]));

        await client.GetResponseAsync([], new ChatOptions());

        capturedOptions.ShouldNotBeNull();
        capturedOptions.Reasoning.ShouldBeNull();
        capturedOptions.RawRepresentationFactory.ShouldNotBeNull();

        var metadataClient = new Mock<IChatClient>();
        metadataClient.Setup(c => c.GetService(typeof(ChatClientMetadata), null))
            .Returns(new ChatClientMetadata("anthropic", null, "claude-sonnet-4-5"));
        var raw = capturedOptions.RawRepresentationFactory(metadataClient.Object).ShouldBeOfType<MessageCreateParams>();
        raw.Thinking.ShouldNotBeNull();
        var enabled = raw.Thinking.Value.ShouldBeOfType<ThinkingConfigEnabled>();
        enabled.BudgetTokens.ShouldBe(5000);
        // max_tokens must stay above the budget; model is taken from the adapter's metadata
        raw.MaxTokens.ShouldBeGreaterThan(5000);
        ((string)raw.Model).ShouldBe("claude-sonnet-4-5");
    }

    [Fact]
    public async Task GetResponseAsync_ExplicitBudgetLargerThanMaxOutputTokens_ShrinksBudgetToFit()
    {
        ThinkingRequestPolicy.RequestContext.Value = new ThinkingRequestContext
        {
            Thinking = new ThinkingOptions { Effort = ReasoningEffort.Low, BudgetTokens = 8000 },
            ProviderName = "Anthropic"
        };

        var client = new AnthropicThinkingChatClient(_innerClient.Object, adaptiveThinking: false);
        ChatOptions? capturedOptions = null;

        _innerClient.Setup(c => c.GetResponseAsync(
                It.IsAny<IEnumerable<ChatMessage>>(),
                It.IsAny<ChatOptions?>(),
                It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<ChatMessage>, ChatOptions?, CancellationToken>((_, opts, _) => capturedOptions = opts)
            .ReturnsAsync(new ChatResponse([]));

        await client.GetResponseAsync([], new ChatOptions { MaxOutputTokens = 4096, ModelId = "claude-sonnet-4-5" });

        var raw = capturedOptions!.RawRepresentationFactory!(Mock.Of<IChatClient>()).ShouldBeOfType<MessageCreateParams>();
        raw.MaxTokens.ShouldBe(4096);
        raw.Thinking!.Value.ShouldBeOfType<ThinkingConfigEnabled>().BudgetTokens.ShouldBe(4095);
    }

    /// <summary>
    /// adaptive 型号拒收 budget_tokens：显式预算（含 ThinkingMiddleware 按 MaxTokens 自动分配的那份）不得走
    /// RawRepresentationFactory 发出 thinking.type=enabled，改按 Effort 走 Reasoning。
    /// </summary>
    [Fact]
    public async Task GetResponseAsync_AdaptiveModel_IgnoresExplicitBudgetAndUsesEffort()
    {
        ThinkingRequestPolicy.RequestContext.Value = new ThinkingRequestContext
        {
            Thinking = new ThinkingOptions { Effort = ReasoningEffort.Medium, BudgetTokens = 5000 },
            ProviderName = "Anthropic"
        };

        var client = new AnthropicThinkingChatClient(_innerClient.Object, adaptiveThinking: true);
        ChatOptions? capturedOptions = null;

        _innerClient.Setup(c => c.GetResponseAsync(
                It.IsAny<IEnumerable<ChatMessage>>(),
                It.IsAny<ChatOptions?>(),
                It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<ChatMessage>, ChatOptions?, CancellationToken>((_, opts, _) => capturedOptions = opts)
            .ReturnsAsync(new ChatResponse([]));

        await client.GetResponseAsync([], new ChatOptions());

        capturedOptions.ShouldNotBeNull();
        capturedOptions.RawRepresentationFactory.ShouldBeNull();
        capturedOptions.Reasoning.ShouldNotBeNull();
        capturedOptions.Reasoning.Effort.ShouldBe(MeaiReasoningEffort.Medium);
    }

    /// <summary>
    /// adaptive 型号默认不返回推理文本（display=omitted），框架要的是能显示的推理，所以请求摘要。
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task GetResponseAsync_WithEffort_AsksForReasoningSummaries(bool adaptive)
    {
        ThinkingRequestPolicy.RequestContext.Value = new ThinkingRequestContext
        {
            Thinking = new ThinkingOptions { Effort = ReasoningEffort.High },
            ProviderName = "Anthropic"
        };

        var client = new AnthropicThinkingChatClient(_innerClient.Object, adaptiveThinking: adaptive);
        ChatOptions? capturedOptions = null;

        _innerClient.Setup(c => c.GetResponseAsync(
                It.IsAny<IEnumerable<ChatMessage>>(),
                It.IsAny<ChatOptions?>(),
                It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<ChatMessage>, ChatOptions?, CancellationToken>((_, opts, _) => capturedOptions = opts)
            .ReturnsAsync(new ChatResponse([]));

        await client.GetResponseAsync([], new ChatOptions());

        capturedOptions!.Reasoning!.Output.ShouldBe(ReasoningOutput.Summary);
    }

    /// <summary>
    /// 推理上下文跟着整次运行走，单次调用却可以换型号：换上的型号与适配器不是同一种形态（adaptive 客户端上换成
    /// 只认 budget_tokens 的型号），或根本不支持推理时，不得注入，否则 API 直接 400。
    /// </summary>
    [Theory]
    [InlineData(true, "claude-haiku-4-5")]
    [InlineData(false, "claude-opus-5-5")]
    [InlineData(false, "claude-3-5-haiku")]
    public async Task GetResponseAsync_PerCallModelOfAnotherForm_LeavesOptionsUntouched(bool adaptive, string perCallModel)
    {
        ThinkingRequestPolicy.RequestContext.Value = new ThinkingRequestContext
        {
            Thinking = new ThinkingOptions { Effort = ReasoningEffort.High },
            ProviderName = "Anthropic"
        };

        var client = new AnthropicThinkingChatClient(_innerClient.Object, adaptiveThinking: adaptive);
        var originalOptions = new ChatOptions { ModelId = perCallModel };

        await client.GetResponseAsync([], originalOptions);

        _innerClient.Verify(c => c.GetResponseAsync(
            It.IsAny<IEnumerable<ChatMessage>>(),
            It.Is<ChatOptions?>(o => o == originalOptions && o!.Reasoning == null && o.RawRepresentationFactory == null),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// 克隆不得丢字段：此前手写的克隆漏了 AllowMultipleToolCalls 等后加的选项，一开推理它们就从请求里消失。
    /// </summary>
    [Fact]
    public async Task GetResponseAsync_WithThinking_KeepsEveryOtherOption()
    {
        ThinkingRequestPolicy.RequestContext.Value = new ThinkingRequestContext
        {
            Thinking = new ThinkingOptions { Effort = ReasoningEffort.High },
            ProviderName = "Anthropic"
        };

        var client = new AnthropicThinkingChatClient(_innerClient.Object, adaptiveThinking: true);
        ChatOptions? capturedOptions = null;

        _innerClient.Setup(c => c.GetResponseAsync(
                It.IsAny<IEnumerable<ChatMessage>>(),
                It.IsAny<ChatOptions?>(),
                It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<ChatMessage>, ChatOptions?, CancellationToken>((_, opts, _) => capturedOptions = opts)
            .ReturnsAsync(new ChatResponse([]));

        await client.GetResponseAsync([], new ChatOptions { AllowMultipleToolCalls = false, MaxOutputTokens = 2000, Temperature = 0.2f });

        capturedOptions!.AllowMultipleToolCalls.ShouldBe(false);
        capturedOptions.MaxOutputTokens.ShouldBe(2000);
        // the one deliberate exception: Anthropic rejects a temperature while thinking is on
        capturedOptions.Temperature.ShouldBeNull();
    }

    [Fact]
    public async Task GetResponseAsync_WithThinking_DoesNotMutateOriginalOptions()
    {
        ThinkingRequestPolicy.RequestContext.Value = new ThinkingRequestContext
        {
            Thinking = new ThinkingOptions { Effort = ReasoningEffort.High },
            ProviderName = "Anthropic"
        };

        var client = new AnthropicThinkingChatClient(_innerClient.Object, adaptiveThinking: false);
        var originalOptions = new ChatOptions { Temperature = 0.5f };

        _innerClient.Setup(c => c.GetResponseAsync(
                It.IsAny<IEnumerable<ChatMessage>>(),
                It.IsAny<ChatOptions?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChatResponse([]));

        await client.GetResponseAsync([], originalOptions);

        // 原始 options 不应被修改
        originalOptions.AdditionalProperties.ShouldBeNull();
        originalOptions.Reasoning.ShouldBeNull();
    }

    [Fact]
    public async Task GetResponseAsync_NullOptions_CreatesNewOptionsWithThinking()
    {
        ThinkingRequestPolicy.RequestContext.Value = new ThinkingRequestContext
        {
            Thinking = new ThinkingOptions { Effort = ReasoningEffort.Medium },
            ProviderName = "Anthropic"
        };

        var client = new AnthropicThinkingChatClient(_innerClient.Object, adaptiveThinking: false);
        ChatOptions? capturedOptions = null;

        _innerClient.Setup(c => c.GetResponseAsync(
                It.IsAny<IEnumerable<ChatMessage>>(),
                It.IsAny<ChatOptions?>(),
                It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<ChatMessage>, ChatOptions?, CancellationToken>((_, opts, _) => capturedOptions = opts)
            .ReturnsAsync(new ChatResponse([]));

        await client.GetResponseAsync([], null);

        capturedOptions.ShouldNotBeNull();
        capturedOptions.Reasoning!.Effort.ShouldBe(MeaiReasoningEffort.Medium);
    }

    [Fact]
    public async Task GetStreamingResponseAsync_NoThinkingContext_PassesOptionsUnchanged()
    {
        var client = new AnthropicThinkingChatClient(_innerClient.Object, adaptiveThinking: false);
        var originalOptions = new ChatOptions { MaxOutputTokens = 500 };

        await client.GetStreamingResponseAsync([], originalOptions).ToListAsync();

        _innerClient.Verify(c => c.GetStreamingResponseAsync(
            It.IsAny<IEnumerable<ChatMessage>>(),
            It.Is<ChatOptions?>(o => o == originalOptions),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetStreamingResponseAsync_WithThinkingContext_SetsReasoningWithoutMutatingOriginalOptions()
    {
        ThinkingRequestPolicy.RequestContext.Value = new ThinkingRequestContext
        {
            Thinking = new ThinkingOptions { Effort = ReasoningEffort.High },
            ProviderName = "Anthropic"
        };

        var client = new AnthropicThinkingChatClient(_innerClient.Object, adaptiveThinking: false);
        var originalOptions = new ChatOptions { Temperature = 0.5f };
        ChatOptions? capturedOptions = null;

        _innerClient.Setup(c => c.GetStreamingResponseAsync(
                It.IsAny<IEnumerable<ChatMessage>>(),
                It.IsAny<ChatOptions?>(),
                It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<ChatMessage>, ChatOptions?, CancellationToken>((_, opts, _) => capturedOptions = opts)
            .Returns(CreateAsyncEnumerable([CreateUpdate("stream")]));

        var updates = await client.GetStreamingResponseAsync([], originalOptions).ToListAsync();

        updates.Count.ShouldBe(1);
        updates[0].Contents.Count.ShouldBe(1);
        updates[0].Contents[0].ShouldBeOfType<TextContent>().Text.ShouldBe("stream");

        capturedOptions.ShouldNotBeNull();
        capturedOptions.ShouldNotBeSameAs(originalOptions);
        capturedOptions.Reasoning!.Effort.ShouldBe(MeaiReasoningEffort.High);

        originalOptions.Reasoning.ShouldBeNull();
        originalOptions.AdditionalProperties.ShouldBeNull();
    }

    private static async IAsyncEnumerable<ChatResponseUpdate> CreateAsyncEnumerable(IEnumerable<ChatResponseUpdate> updates)
    {
        foreach (var update in updates)
        {
            await Task.Yield();
            yield return update;
        }
    }

    private static ChatResponseUpdate CreateUpdate(string text) => new()
    {
        Role = ChatRole.Assistant,
        Contents = [new TextContent(text)]
    };
}
