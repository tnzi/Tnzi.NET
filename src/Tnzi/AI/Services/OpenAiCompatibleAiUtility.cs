using System.Text.Json.Nodes;

namespace Tnzi.AI.Services;

/// <summary>
/// <see cref="IAiUtility"/> 的核心默认实现 —— 直接向 OpenAI 兼容的
/// <c>/chat/completions</c> 端点发一次请求，零第三方 SDK 依赖。
/// </summary>
/// <remarks>
/// ★存在的理由：让「预置提示词 + 一个问题」这类最常见的 AI 用法不必加载整个
/// <c>Tnzi.AI</c> 模块（那会带来一批实体表、默认控制器和一组权限码）。
/// 实现只用 in-box 的 <see cref="HttpClient"/> 与 <c>System.Text.Json</c>，
/// 核心因此不新增任何 NuGet 依赖 —— 与 <c>Tnzi.Documents</c> 用 in-box
/// <c>ClientWebSocket</c> 走 CDP 是同一取舍。
/// <para>
/// 覆盖面：OpenAI / Azure OpenAI / DeepSeek / Kimi / GLM / MiniMax / 通义 /
/// Ollama / vLLM 等所有说 OpenAI 协议的端点，以及 Anthropic 的 OpenAI 兼容端点。
/// 需要原生 Anthropic 协议、思考内容、降级链时加载 <c>Tnzi.AI</c>，
/// 它会用基于 <c>Microsoft.Extensions.AI</c> 的实现替换本类。
/// </para>
/// <para>
/// ★刻意不对 <c>BaseUrl</c> 跑 <see cref="Tnzi.Http.EgressGuard"/>：该值来自
/// <c>appsettings</c>，是部署方自己声明的信任边界，不是不可信输入；而 SSRF 守卫会
/// 拒绝 loopback 与私有网段，那恰恰是 Ollama / vLLM 等本地模型的正常部署形态。
/// 守卫属于「URL 由运行时输入决定」的场景（MCP 服务器注册、A2A 等，均在 <c>Tnzi.AI</c>）。
/// 调用方自带的提供商（<see cref="AiUtilityCallOptions.Provider"/>）同样不跑守卫：地址是调用方代码
/// 显式交进来的，信任边界归调用方（见 <see cref="AiUtilityInlineProvider"/>）。
/// </para>
/// </remarks>
[ExperimentalApi(Reason = "AI abstractions are evolving")]
public class OpenAiCompatibleAiUtility : IAiUtility
{
    /// <summary>BaseUrl 未配置时使用的官方端点。</summary>
    private const string DefaultBaseUrl = "https://api.openai.com/v1";

    /// <summary>失败重试次数上限（不含首次尝试）。</summary>
    private const int MaxRetryAttempts = 2;

    /// <summary>重试基准退避（指数增长）。</summary>
    private static readonly TimeSpan RetryBaseDelay = TimeSpan.FromMilliseconds(500);

    /// <summary>重试等待的上限，避免尊重 Retry-After 时被拖住整个请求。</summary>
    private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromSeconds(10);

    /// <summary>
    /// 未设置 <c>TimeoutSeconds</c> 时每次尝试的超时。取值就是此前实际生效的 <see cref="HttpClient"/> 默认值，
    /// 未设置超时的部署行为不变。
    /// </summary>
    private static readonly TimeSpan DefaultAttemptTimeout = TimeSpan.FromSeconds(100);

    private static readonly JsonSerializerOptions RequestJsonOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IOptionsMonitor<AiProviderRegistryOptions> _providers;
    private readonly IOptionsMonitor<AiUtilityOptions> _utilityOptions;
    private readonly ILogger<OpenAiCompatibleAiUtility> _logger;
    private readonly TimeProvider _timeProvider;

    public OpenAiCompatibleAiUtility(
        IHttpClientFactory httpClientFactory,
        IOptionsMonitor<AiProviderRegistryOptions> providers,
        IOptionsMonitor<AiUtilityOptions> utilityOptions,
        ILogger<OpenAiCompatibleAiUtility>? logger = null,
        TimeProvider? timeProvider = null)
    {
        _httpClientFactory = Check.NotNull(httpClientFactory);
        _providers = Check.NotNull(providers);
        _utilityOptions = Check.NotNull(utilityOptions);
        _logger = logger ?? NullLogger<OpenAiCompatibleAiUtility>.Instance;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <inheritdoc />
    /// <remarks>
    /// 只看配置来源：有一个已启用、且拿得到 API Key 的提供商就算可用。
    /// 刻意不缓存 —— <see cref="IOptionsMonitor{TOptions}"/> 的读取是内存字典查找，
    /// 而缓存会让配置热更新后本属性继续报旧答案。
    /// </remarks>
    public bool IsAvailable
    {
        get
        {
            var provider = _providers.CurrentValue.ResolveEnabled();
            return provider != null && !string.IsNullOrWhiteSpace(ResolveApiKey(provider));
        }
    }

    /// <inheritdoc />
    /// <remarks>图片按 OpenAI 的内容部件形式发出（见 <see cref="ExecuteWithImagesAsync"/>）。</remarks>
    public bool SupportsImageInput => true;

    /// <inheritdoc />
    /// <remarks>
    /// <see cref="AiUtilityCallOptions.Provider"/> 设置时完全绕过 <c>AI:Providers</c>；
    /// 两条路径在「解析出目标」之后共用同一段发送、重试与响应解析。
    /// </remarks>
    public async Task<string?> ExecuteAsync(
        string systemPrompt,
        string userMessage,
        AiUtilityCallOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var response = await ExecuteForResponseAsync(systemPrompt, userMessage, options, cancellationToken);
        return string.IsNullOrEmpty(response?.Text) ? null : response.Text;
    }

    /// <inheritdoc />
    /// <remarks>
    /// 停止原因读 <c>choices[0].finish_reason</c>，用量读 <c>usage.prompt_tokens</c> / <c>completion_tokens</c> /
    /// <c>prompt_tokens_details.cached_tokens</c>，模型取响应自报的 <c>model</c>、没报时取请求的模型；
    /// 提供商是配置名，调用方自带提供商时是它的日志描述（<see cref="AiUtilityInlineProvider.DescribeForLog"/>）。
    /// 回答里带 <c>tool_calls</c> 时一律报 <see cref="AiUtilityFinishReason.ToolCalls"/>：utility 调用不给工具，
    /// 模型仍要调就说明它没按要求作答，有的提供商此时写的却是 stop。
    /// </remarks>
    public Task<AiUtilityResponse?> ExecuteForResponseAsync(
        string systemPrompt,
        string userMessage,
        AiUtilityCallOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        Check.NotNullOrWhiteSpace(systemPrompt);
        Check.NotNullOrWhiteSpace(userMessage);

        return ExecuteCoreAsync(systemPrompt, userMessage, options, cancellationToken);
    }

    /// <inheritdoc />
    /// <remarks>
    /// 用户消息的 <c>content</c> 是部件数组：一个 <c>text</c> 部件，再每张图片一个 <c>image_url</c> 部件，
    /// 地址是 <see cref="AiUtilityImage.ToDataUrl"/>。不带 <c>detail</c>：OpenAI 默认 auto，Anthropic 忽略它。
    /// 重试、超时、停止原因与用量的读法与 <see cref="ExecuteForResponseAsync"/> 相同。
    /// </remarks>
    public Task<AiUtilityResponse?> ExecuteWithImagesAsync(
        string systemPrompt,
        string userMessage,
        IReadOnlyList<AiUtilityImage> images,
        AiUtilityCallOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        Check.NotNullOrWhiteSpace(systemPrompt);
        Check.NotNullOrWhiteSpace(userMessage);
        AiUtilityImage.ThrowIfInvalid(images);

        var parts = new List<object>(images.Count + 1) { new TextPart(userMessage) };
        parts.AddRange(images.Select(image => new ImagePart(new ImageUrl(image.ToDataUrl()))));

        return ExecuteCoreAsync(systemPrompt, parts, options, cancellationToken);
    }

    /// <summary>
    /// 解析目标、拼请求体、发送并读回完整结果；<paramref name="userContent"/> 是字符串或部件数组。
    /// </summary>
    private async Task<AiUtilityResponse?> ExecuteCoreAsync(
        string systemPrompt,
        object userContent,
        AiUtilityCallOptions? options,
        CancellationToken cancellationToken)
    {
        var defaults = _utilityOptions.CurrentValue;
        var target = options?.Provider is { } inline
            ? ResolveInlineTarget(inline, options.Model)
            : ResolveConfiguredTarget(options?.Model ?? defaults.Model);
        if (target == null)
        {
            return null;
        }

        var payload = new ChatCompletionRequest(
            Model: target.Model,
            Messages:
            [
                new ChatCompletionMessage("system", systemPrompt),
                new ChatCompletionMessage("user", userContent)
            ],
            MaxTokens: options?.MaxTokens ?? defaults.MaxTokens,
            // 没配就不发（null 不进请求体）；型号不收采样参数时配了也不发，否则整次调用 400
            Temperature: ModelSamplingSupport.AcceptsSamplingParameters(target.Model)
                ? options?.Temperature ?? defaults.Temperature
                : null)
        {
            Reasoning = BuildReasoningFields(target, AiUtilityEffort.Resolve(options?.Effort, defaults.Effort, _logger))
        };

        try
        {
            return await SendWithRetryAsync(target, payload, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw; // 调用方主动取消应向上传播
        }
        catch (Exception ex)
        {
            // 不把异常对象交给日志：抹不到它。改记抹掉密钥与图片内容后的全文（含内层异常与堆栈）。
            _logger.LogWarning("IAiUtility call failed for provider '{Provider}': {Error}",
                target.Provider.Name, Redact(ex.ToString(), target.ApiKey));
            return null;
        }
    }

    /// <summary>
    /// 推理强度在本次请求体里落成的顶层字段；不带强度、模型不收或这家的 OpenAI 兼容端点不收时为 <see langword="null"/>。
    /// </summary>
    /// <remarks>
    /// 与聊天 / Agent 路径同一套判断：模型要在 <see cref="ModelCapabilities"/> 的推理表里且推理不是常开的，
    /// 形态按提供商名与端点主机识别（<see cref="ThinkingPayloadFormats"/>），字段取自同一张映射表（<see cref="ThinkingPayload"/>）。
    /// 识别成 Anthropic 时不发：本实现走的是它的 OpenAI 兼容端点，推理强度要经原生协议，那需要加载 <c>Tnzi.AI</c>。
    /// </remarks>
    private Dictionary<string, JsonElement>? BuildReasoningFields(ResolvedTarget target, ReasoningEffort? effort)
    {
        if (effort is not { } requested)
        {
            return null;
        }

        if (!ModelCapabilities.SupportsReasoning(target.Model) || ModelCapabilities.IsAlwaysOnReasoning(target.Model))
        {
            _logger.LogDebug(
                "IAiUtility reasoning effort {Effort} not sent: model '{Model}' (provider '{Provider}') takes no reasoning effort.",
                requested, target.Model, target.Provider.Name);
            return null;
        }

        var format = ThinkingPayloadFormats.Resolve(target.Provider.Name, providerType: null, target.Endpoint.ToString(), target.Model);
        var fields = ThinkingPayload.BuildFields(format, requested, budgetTokens: null, target.Model);
        if (fields == null && requested != ReasoningEffort.None)
        {
            _logger.LogDebug(
                "IAiUtility reasoning effort {Effort} not sent: provider '{Provider}' ({Format}) takes none over the OpenAI-compatible endpoint.",
                requested, target.Provider.Name, format);
        }

        return fields?.ToDictionary(field => field.Key, field => JsonSerializer.SerializeToElement(field.Value));
    }

    /// <summary>
    /// 从 <c>AI:Providers</c> 解析本次调用的目标；解析不出时记 Warning 并返回 <see langword="null"/>。
    /// </summary>
    private ResolvedTarget? ResolveConfiguredTarget(string? requestedModel)
    {
        var registry = _providers.CurrentValue;
        var provider = registry.ResolveEnabled();
        if (provider == null)
        {
            _logger.LogWarning(
                "IAiUtility call skipped: no enabled provider named '{Provider}' under AI:Providers. " +
                "Configure one, or load the Tnzi.AI module for database-backed providers.",
                registry.DefaultProvider);
            return null;
        }

        var apiKey = ResolveApiKey(provider);
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            _logger.LogWarning(
                "IAiUtility call skipped: provider '{Provider}' has no ApiKey. " +
                "Set AI:Providers:{ConfigKey}:ApiKey or the environment variable {EnvVar}.",
                provider.Name, provider.Name, ApiKeyEnvironmentVariable(provider.Name));
            return null;
        }

        var model = ResolveModel(provider, requestedModel);
        if (model == null)
        {
            _logger.LogWarning(
                "IAiUtility call skipped: no model resolved for provider '{Provider}'. " +
                "Set AI:Providers:{ConfigKey}:DefaultModel or AI:Utility:Model.",
                provider.Name, provider.Name);
            return null;
        }

        if (!TryBuildEndpoint(provider.BaseUrl, out var endpoint))
        {
            _logger.LogWarning(
                "IAiUtility call skipped: provider '{Provider}' BaseUrl '{BaseUrl}' is not a valid http(s) URL.",
                provider.Name, provider.BaseUrl);
            return null;
        }

        return new ResolvedTarget(provider, AiUtilityHttpClientNames.For(provider.Name), endpoint, apiKey, model);
    }

    /// <summary>
    /// 从调用方自带的提供商解析本次调用的目标；不合法时记 Warning 并返回 <see langword="null"/>。
    /// </summary>
    /// <remarks>
    /// 日志只写 <see cref="AiUtilityInlineProvider.DescribeForLog"/>（主机名）：
    /// 不写地址全文（查询串可能带凭据，地址栏也可能被误填成密钥），更不写密钥。
    /// 模型不查别名字典、不回退 <c>AI:Utility:Model</c> —— 那些名字是给配置提供商定的。
    /// </remarks>
    private ResolvedTarget? ResolveInlineTarget(AiUtilityInlineProvider inline, string? requestedModel)
    {
        var label = inline.DescribeForLog();

        var error = inline.GetValidationError();
        if (error != null)
        {
            _logger.LogWarning("IAiUtility call skipped: caller-supplied provider '{Provider}' is invalid: {Reason}.", label, error);
            return null;
        }

        var model = string.IsNullOrWhiteSpace(requestedModel) ? inline.DefaultModel : requestedModel;
        if (string.IsNullOrWhiteSpace(model))
        {
            _logger.LogWarning(
                "IAiUtility call skipped: no model resolved for caller-supplied provider '{Provider}'. " +
                "Set AiUtilityCallOptions.Model or AiUtilityInlineProvider.DefaultModel.",
                label);
            return null;
        }

        if (!TryBuildEndpoint(inline.BaseUrl.Trim(), out var endpoint))
        {
            _logger.LogWarning("IAiUtility call skipped: caller-supplied provider '{Provider}' BaseUrl is not a valid http(s) URL.", label);
            return null;
        }

        // 只承载日志标签与超时；密钥随 ResolvedTarget 走，不进这个对象。
        var provider = new AiProviderOptions { Name = label, Enabled = true, TimeoutSeconds = inline.TimeoutSeconds };
        return new ResolvedTarget(provider, AiUtilityHttpClientNames.Inline, endpoint, inline.ApiKey, model);
    }

    /// <summary>
    /// 发起请求并按「可重试失败」判据重试。
    /// </summary>
    /// <remarks>
    /// ★不复用 <c>ResiliencePipelineNames.Default</c>：那条通用管线是给消费应用调外部服务用的，
    /// 框架自身的重试各带自己的失败判据与预算（见该常量的注释）。这里的判据是
    /// 429 / 5xx / 传输层异常 / 超时，且尊重 <c>Retry-After</c>。
    /// </remarks>
    private async Task<AiUtilityResponse?> SendWithRetryAsync(ResolvedTarget target, ChatCompletionRequest payload, CancellationToken cancellationToken)
    {
        var provider = target.Provider;
        var client = _httpClientFactory.CreateClient(target.ClientName);
        var body = JsonSerializer.Serialize(payload, RequestJsonOptions);

        for (var attempt = 0; ; attempt++)
        {
            using var attemptTimeout = new AttemptTimeout(AttemptTimeoutOf(provider), _timeProvider, cancellationToken);
            var effectiveToken = attemptTimeout.Token;

            TimeSpan? retryDelay;
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, target.Endpoint)
                {
                    Content = new StringContent(body, Encoding.UTF8, "application/json")
                };
                request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + target.ApiKey);

                using var response = await client.SendAsync(request, effectiveToken);

                if (response.IsSuccessStatusCode)
                {
                    var content = await response.Content.ReadAsStringAsync(effectiveToken);
                    return ParseCompletion(content, target);
                }

                retryDelay = ResolveRetryDelay(response, attempt);
                if (retryDelay == null)
                {
                    await LogFailureAsync(response, target, effectiveToken);
                    return null;
                }

                _logger.LogDebug(
                    "Provider '{Provider}' returned {Status}; retrying in {Delay}ms (attempt {Attempt}/{Max})",
                    provider.Name, (int)response.StatusCode, retryDelay.Value.TotalMilliseconds, attempt + 1, MaxRetryAttempts);
            }
            catch (HttpRequestException ex) when (attempt < MaxRetryAttempts)
            {
                retryDelay = BackoffDelay(attempt);
                _logger.LogDebug(
                    "Provider '{Provider}' transport failure; retrying in {Delay}ms (attempt {Attempt}/{Max}): {Error}",
                    provider.Name, retryDelay.Value.TotalMilliseconds, attempt + 1, MaxRetryAttempts,
                    Redact(ex.ToString(), target.ApiKey));
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && attempt < MaxRetryAttempts)
            {
                // 超时（本地 CTS 触发），不是调用方取消
                retryDelay = BackoffDelay(attempt);
                _logger.LogDebug(
                    "Provider '{Provider}' timed out after {Timeout}; retrying in {Delay}ms (attempt {Attempt}/{Max})",
                    provider.Name, DescribeTimeout(provider), retryDelay.Value.TotalMilliseconds, attempt + 1, MaxRetryAttempts);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                _logger.LogWarning(
                    "Provider '{Provider}' timed out after {Timeout} and retries are exhausted",
                    provider.Name, DescribeTimeout(provider));
                return null;
            }

            // 退避与 Retry-After 换算都走注入的时钟：与每次尝试的超时同一口径，测试与宿主替换时钟时才不会一半快进一半真等。
            await Task.Delay(retryDelay.Value, _timeProvider, cancellationToken);
        }
    }

    /// <summary>
    /// 把 OpenAI 兼容响应投影成 <see cref="AiUtilityResponse"/>：首个 choice 的文本与停止原因、用量、实际模型。
    /// </summary>
    /// <returns>响应不是 JSON 或没有 choice 时返回 <see langword="null"/>（记 Warning）；choice 没有文本时文本为空串。</returns>
    private AiUtilityResponse? ParseCompletion(string responseBody, ResolvedTarget target)
    {
        var providerName = target.Provider.Name;
        try
        {
            using var document = JsonDocument.Parse(responseBody);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("choices", out var choices)
                || choices.ValueKind != JsonValueKind.Array
                || choices.GetArrayLength() == 0)
            {
                _logger.LogWarning("Provider '{Provider}' returned a response without any choices", providerName);
                return null;
            }

            var choice = choices[0];
            var message = choice.ValueKind == JsonValueKind.Object && choice.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.Object
                ? m
                : default;

            string? text = null;
            if (message.ValueKind == JsonValueKind.Object
                && message.TryGetProperty("content", out var content)
                && content.ValueKind == JsonValueKind.String)
            {
                text = content.GetString()?.Trim();
            }
            else
            {
                // 纯推理模型可能只回 reasoning_content 而 content 为空，视同无结果。
                _logger.LogWarning("Provider '{Provider}' returned a choice without text content", providerName);
            }

            var callsTools = message.ValueKind == JsonValueKind.Object
                && message.TryGetProperty("tool_calls", out var toolCalls)
                && toolCalls.ValueKind == JsonValueKind.Array
                && toolCalls.GetArrayLength() > 0;

            var usage = root.TryGetProperty("usage", out var u) && u.ValueKind == JsonValueKind.Object ? u : default;

            return new AiUtilityResponse
            {
                Text = text ?? string.Empty,
                FinishReason = callsTools ? AiUtilityFinishReason.ToolCalls : MapFinishReason(StringOf(choice, "finish_reason")),
                Provider = providerName,
                Model = StringOf(root, "model") is { Length: > 0 } reported ? reported : target.Model,
                InputTokens = IntOf(usage, "prompt_tokens"),
                OutputTokens = IntOf(usage, "completion_tokens"),
                CachedInputTokens = usage.ValueKind == JsonValueKind.Object
                    && usage.TryGetProperty("prompt_tokens_details", out var details)
                        ? IntOf(details, "cached_tokens")
                        : null
            };
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "Provider '{Provider}' returned a non-JSON response", providerName);
            return null;
        }
    }

    /// <summary>
    /// <c>finish_reason</c> 到 <see cref="AiUtilityFinishReason"/>。OpenAI 的取值之外也认 Anthropic 原生协议的名字
    /// （<c>end_turn</c> / <c>max_tokens</c> 等），有的兼容网关会原样透传它们。
    /// </summary>
    private static AiUtilityFinishReason MapFinishReason(string? reason) => reason?.ToLowerInvariant() switch
    {
        "stop" or "end_turn" or "stop_sequence" => AiUtilityFinishReason.Stop,
        "length" or "max_tokens" => AiUtilityFinishReason.Length,
        "tool_calls" or "function_call" or "tool_use" => AiUtilityFinishReason.ToolCalls,
        "content_filter" or "refusal" => AiUtilityFinishReason.ContentFilter,
        _ => AiUtilityFinishReason.Unknown
    };

    private static string? StringOf(JsonElement element, string property)
        => element.ValueKind == JsonValueKind.Object
           && element.TryGetProperty(property, out var value)
           && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static int? IntOf(JsonElement element, string property)
        => element.ValueKind == JsonValueKind.Object
           && element.TryGetProperty(property, out var value)
           && value.ValueKind == JsonValueKind.Number
           && value.TryGetInt64(out var number)
            ? (int)Math.Clamp(number, 0, int.MaxValue)
            : null;

    /// <summary>
    /// 返回本次失败应等待的时长；返回 <see langword="null"/> 表示不可重试或次数已用尽。
    /// </summary>
    private TimeSpan? ResolveRetryDelay(HttpResponseMessage response, int attempt)
    {
        if (attempt >= MaxRetryAttempts)
        {
            return null;
        }

        var status = (int)response.StatusCode;
        var retryable = status == 429 || status >= 500;
        if (!retryable)
        {
            return null;
        }

        var retryAfter = response.Headers.RetryAfter;
        var hinted = retryAfter?.Delta
            ?? (retryAfter?.Date is { } date ? date - _timeProvider.GetUtcNow() : null);

        if (hinted is { } delay && delay > TimeSpan.Zero)
        {
            return delay > MaxRetryDelay ? MaxRetryDelay : delay;
        }

        return BackoffDelay(attempt);
    }

    /// <summary>
    /// 超时时长的日志描述。
    /// </summary>
    private static string DescribeTimeout(AiProviderOptions provider)
        => AttemptTimeoutOf(provider).TotalSeconds.ToString(CultureInfo.InvariantCulture) + "s";

    /// <summary>每次尝试的超时：<c>TimeoutSeconds</c>，未设置时 <see cref="DefaultAttemptTimeout"/>。</summary>
    private static TimeSpan AttemptTimeoutOf(AiProviderOptions provider)
        => provider.TimeoutSeconds is { } seconds && seconds > 0 ? TimeSpan.FromSeconds(seconds) : DefaultAttemptTimeout;

    /// <summary>
    /// 把 <paramref name="text"/> 里的密钥换成 <c>***</c>、图片编码（见 <see cref="AiUtilityImage.RedactEncodedData"/>）换成占位符。
    /// 用在所有要写进日志的第三方文本上（错误响应体、异常全文）：有的提供商在 401 里回显收到的密钥，
    /// 在 400 里回显出错的那段请求（可能就是图片）。
    /// </summary>
    private static string Redact(string text, string apiKey)
        => AiUtilityImage.RedactEncodedData(text.Replace(apiKey, "***", StringComparison.Ordinal));

    private static TimeSpan BackoffDelay(int attempt)
        => TimeSpan.FromMilliseconds(RetryBaseDelay.TotalMilliseconds * Math.Pow(2, attempt));

    /// <remarks>
    /// 响应体先抹掉密钥再截断：有的提供商在 401 里回显收到的密钥，先截断可能把它切成半截而漏抹。
    /// </remarks>
    private async Task LogFailureAsync(HttpResponseMessage response, ResolvedTarget target, CancellationToken ct)
    {
        string detail;
        try
        {
            var content = Redact(await response.Content.ReadAsStringAsync(ct), target.ApiKey);
            detail = content.FitToLength(500);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            detail = "<response body unavailable>";
        }

        _logger.LogWarning(
            "Provider '{Provider}' returned {Status}: {Detail}",
            target.Provider.Name, (int)response.StatusCode, detail);
    }

    /// <summary>
    /// 一次尝试的超时令牌：调用方取消或到时即取消。
    /// </summary>
    /// <remarks>
    /// ★超时由这里<b>独自</b>决定：<c>CoreServicesModule</c> 把本类用到的命名客户端的
    /// <see cref="HttpClient.Timeout"/> 设为无限。否则 HttpClient 默认的 100 秒会先到，
    /// <c>TimeoutSeconds</c> 超过 100 的配置被静默截在 100 秒。
    /// 刻意不在这里改 <c>HttpClient.Timeout</c>：命名客户端由工厂共享，就地改会波及并发请求。
    /// </remarks>
    private sealed class AttemptTimeout : IDisposable
    {
        private readonly CancellationTokenSource _timeout;
        private readonly CancellationTokenSource _linked;

        public AttemptTimeout(TimeSpan timeout, TimeProvider timeProvider, CancellationToken callerToken)
        {
            _timeout = new CancellationTokenSource(timeout, timeProvider);
            _linked = CancellationTokenSource.CreateLinkedTokenSource(callerToken, _timeout.Token);
        }

        public CancellationToken Token => _linked.Token;

        public void Dispose()
        {
            _linked.Dispose();
            _timeout.Dispose();
        }
    }

    /// <summary>
    /// 解析模型名：先查别名字典，再回退提供商默认模型。
    /// </summary>
    private static string? ResolveModel(AiProviderOptions provider, string? requested)
    {
        if (requested != null && provider.Models?.TryGetValue(requested, out var aliased) == true)
        {
            return aliased;
        }

        var model = requested ?? provider.DefaultModel;
        return string.IsNullOrWhiteSpace(model) ? null : model;
    }

    /// <summary>
    /// 解析 API Key：配置值优先，留空时回退环境变量。
    /// </summary>
    private static string? ResolveApiKey(AiProviderOptions provider)
    {
        if (!string.IsNullOrWhiteSpace(provider.ApiKey))
        {
            return provider.ApiKey;
        }

        return Environment.GetEnvironmentVariable(ApiKeyEnvironmentVariable(provider.Name));
    }

    private static string ApiKeyEnvironmentVariable(string providerName)
        => "AI__" + providerName.ToUpperInvariant() + "__APIKEY";

    /// <summary>
    /// 拼出 <c>/chat/completions</c> 端点；BaseUrl 非法时返回 <see langword="false"/>。
    /// </summary>
    private static bool TryBuildEndpoint(string? configuredBaseUrl, out Uri endpoint)
    {
        endpoint = null!;

        var baseUrl = string.IsNullOrWhiteSpace(configuredBaseUrl) ? DefaultBaseUrl : configuredBaseUrl.TrimEnd('/');
        if (!Uri.TryCreate(baseUrl + "/chat/completions", UriKind.Absolute, out var uri))
        {
            return false;
        }

        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
        {
            return false;
        }

        endpoint = uri;
        return true;
    }

    /// <summary>
    /// 一次调用解析出的目标：日志标签与超时（<paramref name="Provider"/>）、命名客户端、端点、密钥、模型。
    /// </summary>
    /// <remarks><see cref="ToString"/> 被覆写成只输出标签 —— 记录类型默认会把 <paramref name="ApiKey"/> 一起打印出来。</remarks>
    private sealed record ResolvedTarget(AiProviderOptions Provider, string ClientName, Uri Endpoint, string ApiKey, string Model)
    {
        public override string ToString() => Provider.Name;
    }

    private sealed record ChatCompletionRequest(
        [property: JsonPropertyName("model")] string Model,
        [property: JsonPropertyName("messages")] IReadOnlyList<ChatCompletionMessage> Messages,
        [property: JsonPropertyName("max_tokens")] int? MaxTokens,
        [property: JsonPropertyName("temperature")] double? Temperature)
    {
        /// <summary>推理强度的顶层字段（<see cref="ThinkingPayload.BuildFields"/>）；null 时请求体里没有任何推理参数。</summary>
        /// <remarks>
        /// ★是 <see cref="JsonElement"/> 字典而不是 <see cref="JsonObject"/>：<see cref="JsonObject"/> 作扩展数据序列化时被当成一个值整个写出
        /// （<c>{"model":"m",{"reasoning_effort":"high"}}</c>），请求体不再是合法 JSON。
        /// </remarks>
        [JsonExtensionData]
        public Dictionary<string, JsonElement>? Reasoning { get; init; }
    }

    /// <summary>一条消息；<paramref name="Content"/> 是字符串，或（带图片时）部件数组。按运行时类型序列化。</summary>
    private sealed record ChatCompletionMessage(
        [property: JsonPropertyName("role")] string Role,
        [property: JsonPropertyName("content")] object Content);

    private sealed record TextPart([property: JsonPropertyName("text")] string Text)
    {
        [JsonPropertyName("type")]
        [JsonPropertyOrder(-1)]
        public string Type => "text";
    }

    private sealed record ImagePart([property: JsonPropertyName("image_url")] ImageUrl ImageUrl)
    {
        [JsonPropertyName("type")]
        [JsonPropertyOrder(-1)]
        public string Type => "image_url";
    }

    private sealed record ImageUrl([property: JsonPropertyName("url")] string Url);
}
