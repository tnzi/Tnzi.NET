namespace Tnzi.AI.Tests.Infrastructure;

/// <summary>
/// 线路级断言：<see cref="AnthropicChatClientProvider"/> 建出来的客户端把 API 密钥放在哪个请求头、带哪个 API 版本。
/// </summary>
/// <remarks>
/// SDK 13 把 <c>ApiKey</c> 从 <c>x-api-key</c> 改成 <c>Authorization: Bearer</c>，编译不报任何错。
/// 官方端点两种都收；自定义 BaseUrl（兼容网关、第三方兼容端点）认的是 <c>x-api-key</c>，所以那里照旧发 <c>x-api-key</c>。
/// </remarks>
public class AnthropicCredentialWireTests
{
    private const string Key = "sk-ant-test-key";

    [Fact]
    public async Task OfficialEndpoint_SendsTheKeyAsBearer()
    {
        var (client, handler) = Create(baseUrl: null);

        await client.GetResponseAsync([new ChatMessage(ChatRole.User, "hi")]);

        var request = handler.LastRequest.ShouldNotBeNull();
        request.RequestUri!.Host.ShouldBe("api.anthropic.com");
        request.Headers.Authorization.ShouldNotBeNull();
        request.Headers.Authorization!.Scheme.ShouldBe("Bearer");
        request.Headers.Authorization.Parameter.ShouldBe(Key);
        request.Headers.Contains(AnthropicChatClientProvider.ApiKeyHeader).ShouldBeFalse();
    }

    [Fact]
    public async Task CustomBaseUrl_SendsTheKeyAsXApiKey_AndNoAuthorization()
    {
        var (client, handler) = Create(baseUrl: "https://gateway.example.com/anthropic/");

        await client.GetResponseAsync([new ChatMessage(ChatRole.User, "hi")]);

        var request = handler.LastRequest.ShouldNotBeNull();
        request.RequestUri!.ToString().ShouldStartWith("https://gateway.example.com/anthropic/");
        request.Headers.GetValues(AnthropicChatClientProvider.ApiKeyHeader).ShouldBe([Key]);
        request.Headers.Authorization.ShouldBeNull();
    }

    [Fact]
    public async Task CustomBaseUrl_DoesNotPickUpAnApiKeyFromTheEnvironment()
    {
        var previous = Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY");
        Environment.SetEnvironmentVariable("ANTHROPIC_API_KEY", "key-from-environment");
        try
        {
            var (client, handler) = Create(baseUrl: "https://gateway.example.com/");

            await client.GetResponseAsync([new ChatMessage(ChatRole.User, "hi")]);

            var request = handler.LastRequest.ShouldNotBeNull();
            request.Headers.Authorization.ShouldBeNull();
            request.Headers.GetValues(AnthropicChatClientProvider.ApiKeyHeader).ShouldBe([Key]);
        }
        finally
        {
            Environment.SetEnvironmentVariable("ANTHROPIC_API_KEY", previous);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("https://gateway.example.com/")]
    public async Task Requests_UseApiVersion20261021(string? baseUrl)
    {
        var (client, handler) = Create(baseUrl);

        await client.GetResponseAsync([new ChatMessage(ChatRole.User, "hi")]);

        handler.LastRequest.ShouldNotBeNull().Headers.GetValues("anthropic-version").ShouldBe(["2026-10-21"]);
    }

    private static (IChatClient Client, AnthropicWireHarness.CapturingHandler Handler) Create(string? baseUrl)
    {
        var handler = new AnthropicWireHarness.CapturingHandler();
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(() => new HttpClient(handler));
        var provider = new AnthropicChatClientProvider(factory.Object, Mock.Of<ILogger<AnthropicChatClientProvider>>());

        var client = provider.CreateChatClient(
            new ProviderOptions { Name = "Anthropic", ApiKey = Key, BaseUrl = baseUrl },
            "claude-sonnet-5-5");
        return (client, handler);
    }
}
