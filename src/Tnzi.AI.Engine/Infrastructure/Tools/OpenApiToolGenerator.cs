namespace Tnzi.AI.Engine.Infrastructure.Tools;

/// <summary>
/// 从 OpenAPI 3.x 规范自动生成 AITool 列表
/// </summary>
/// <remarks>
/// <para>
/// 解析 OpenAPI JSON 规范，将每个 API 端点转换为一个 AITool，
/// 使 AI Agent 能够通过函数调用方式访问外部 REST API。
/// </para>
/// <para>
/// 支持 path 参数、query 参数和 request body 的提取，
/// 以及通过 IncludeOperations / ExcludeOperations 过滤端点。
/// </para>
/// <para>
/// 本类是单例，<see cref="GenerateToolsAsync"/> 按规范缓存生成结果 <see cref="SpecCacheDuration"/>：
/// 工具清单在每次 Agent 解析时都要取，按请求拉取意味着每轮对话在第一个 token 之前先对每份规范发一次远程 GET。
/// 配置变更时整体失效；刷新失败时沿用上一次成功的结果（记 Warning），一次短暂的规范主机故障不会让这些工具消失。
/// </para>
/// </remarks>
[ExperimentalApi(Reason = "OpenAPI tool generation is evolving")]
public partial class OpenApiToolGenerator
{
    /// <summary>一份规范生成的工具缓存多久；过期后下一次解析重新拉取（远端规范可能已更新）</summary>
    public static readonly TimeSpan SpecCacheDuration = TimeSpan.FromMinutes(5);

    /// <summary>刷新失败、沿用旧结果时，隔多久再试（避免故障期间每个请求都去拉一次）</summary>
    public static readonly TimeSpan FailedRefreshRetryDelay = TimeSpan.FromSeconds(30);

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IOptionsMonitor<AIOptions> _aiOptions;
    private readonly ILogger<OpenApiToolGenerator> _logger;
    private readonly TimeProvider _timeProvider;
    private readonly ConcurrentDictionary<string, SpecCacheEntry> _specCache = new(StringComparer.Ordinal);

    public OpenApiToolGenerator(
        IHttpClientFactory httpClientFactory,
        IOptionsMonitor<AIOptions> aiOptions,
        ILogger<OpenApiToolGenerator> logger,
        TimeProvider? timeProvider = null)
    {
        _httpClientFactory = Check.NotNull(httpClientFactory);
        _aiOptions = Check.NotNull(aiOptions);
        _logger = Check.NotNull(logger);
        _timeProvider = timeProvider ?? TimeProvider.System;

        // 规范地址、请求头、过滤条件都在配置里：配置一变，缓存的工具就不再对应当前配置
        _aiOptions.OnChange(_ => _specCache.Clear());
    }

    /// <summary>
    /// 从所有已配置的 OpenAPI 规范生成 AITool 列表（每份规范的结果缓存 <see cref="SpecCacheDuration"/>）
    /// </summary>
    /// <param name="ct">取消令牌</param>
    /// <returns>生成的 AITool 列表；禁用时返回空列表</returns>
    public virtual async Task<IReadOnlyList<AITool>> GenerateToolsAsync(CancellationToken ct = default)
    {
        var options = _aiOptions.CurrentValue.OpenApiTools;
        if (options == null || !options.Enabled || options.Specs.Count == 0)
        {
            return Array.Empty<AITool>();
        }

        var allTools = new List<AITool>();
        var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var fetched = 0;

        foreach (var spec in options.Specs)
        {
            if (string.IsNullOrWhiteSpace(spec.Url) || string.IsNullOrWhiteSpace(spec.Name))
            {
                _logger.LogWarning("Skipping OpenAPI spec with empty URL or Name");
                continue;
            }

            try
            {
                var (tools, fromNetwork) = await GetSpecToolsAsync(spec, ct);
                if (fromNetwork)
                {
                    fetched++;
                }

                foreach (var tool in tools)
                {
                    if (tool.Name != null && seenNames.Add(tool.Name))
                    {
                        allTools.Add(tool);
                    }
                    else
                    {
                        _logger.LogDebug(
                            "OpenAPI tool '{ToolName}' from spec '{SpecName}' skipped (duplicate name)",
                            tool.Name, spec.Name);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex,
                    "Failed to generate tools from OpenAPI spec '{SpecName}' at '{SpecUrl}'. Skipping.",
                    spec.Name, spec.Url);
            }
        }

        if (fetched > 0)
        {
            _logger.LogInformation("Generated {ToolCount} OpenAPI tools from {SpecCount} specs ({FetchedCount} fetched)",
                allTools.Count, options.Specs.Count, fetched);
        }

        return allTools;
    }

    /// <summary>
    /// 取一份规范的工具：缓存未过期直接返回；过期或没有时拉取并重建。
    /// 拉取失败而手里有上一次成功的结果时沿用它，隔 <see cref="FailedRefreshRetryDelay"/> 再试；没有时向上抛。
    /// </summary>
    private async Task<(IReadOnlyList<AITool> Tools, bool FromNetwork)> GetSpecToolsAsync(OpenApiSpec spec, CancellationToken ct)
    {
        var key = spec.Name + "\n" + spec.Url;
        var now = _timeProvider.GetUtcNow();
        if (_specCache.TryGetValue(key, out var cached) && cached.ExpiresAt > now)
        {
            return (cached.Tools, false);
        }

        try
        {
            var tools = await GenerateToolsFromSpecAsync(spec, ct);
            _specCache[key] = new SpecCacheEntry(tools, now + SpecCacheDuration);
            return (tools, true);
        }
        catch (Exception ex) when (cached != null && !ct.IsCancellationRequested)
        {
            _logger.LogWarning(ex,
                "Failed to refresh OpenAPI spec '{SpecName}' at '{SpecUrl}'; keeping the {ToolCount} tools from the last successful fetch",
                spec.Name, spec.Url, cached.Tools.Count);
            _specCache[key] = cached with { ExpiresAt = now + FailedRefreshRetryDelay };
            return (cached.Tools, false);
        }
    }

    private sealed record SpecCacheEntry(IReadOnlyList<AITool> Tools, DateTimeOffset ExpiresAt);

    /// <summary>
    /// 从单个 OpenAPI 规范生成 AITool 列表
    /// </summary>
    /// <param name="spec">OpenAPI 规范配置</param>
    /// <param name="ct">取消令牌</param>
    /// <returns>生成的 AITool 列表</returns>
    public async Task<IReadOnlyList<AITool>> GenerateToolsFromSpecAsync(OpenApiSpec spec, CancellationToken ct = default)
    {
        Check.NotNull(spec);

        var json = await FetchSpecAsync(spec, ct);
        var document = ParseOpenApiDocument(json);
        return GenerateToolsFromDocument(document, spec);
    }

    /// <summary>
    /// 从已解析的 OpenAPI 文档 JSON 生成 AITool 列表（可测试入口）
    /// </summary>
    /// <param name="openApiJson">OpenAPI JSON 字符串</param>
    /// <param name="spec">规范配置（用于过滤和请求头）</param>
    /// <returns>生成的 AITool 列表</returns>
    public IReadOnlyList<AITool> GenerateToolsFromJson(string openApiJson, OpenApiSpec spec)
    {
        Check.NotNullOrWhiteSpace(openApiJson);
        Check.NotNull(spec);

        var document = ParseOpenApiDocument(openApiJson);
        return GenerateToolsFromDocument(document, spec);
    }

    /// <summary>
    /// 拉取 OpenAPI 规范文档
    /// </summary>
    private async Task<string> FetchSpecAsync(OpenApiSpec spec, CancellationToken ct)
    {
        var client = _httpClientFactory.CreateClient("Tnzi.AI.OpenApi");

        // 设置自定义请求头
        foreach (var (key, value) in spec.Headers)
        {
            client.DefaultRequestHeaders.TryAddWithoutValidation(key, value);
        }

        var response = await client.GetAsync(spec.Url, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(ct);
    }

    /// <summary>
    /// 解析 OpenAPI 文档 JSON
    /// </summary>
    private static JsonDocument ParseOpenApiDocument(string json)
    {
        try
        {
            return JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException("Failed to parse OpenAPI document as JSON", ex);
        }
    }

    /// <summary>
    /// 从解析后的 OpenAPI 文档生成 AITool 列表
    /// </summary>
    private IReadOnlyList<AITool> GenerateToolsFromDocument(JsonDocument document, OpenApiSpec spec)
    {
        var tools = new List<AITool>();
        var root = document.RootElement;

        // 提取 servers 基础 URL
        var baseUrl = ExtractBaseUrl(root);

        // 解析 paths
        if (!root.TryGetProperty("paths", out var paths))
        {
            _logger.LogWarning("OpenAPI spec '{SpecName}' has no paths", spec.Name);
            return tools;
        }

        var includeSet = spec.IncludeOperations.Count > 0
            ? new HashSet<string>(spec.IncludeOperations, StringComparer.OrdinalIgnoreCase)
            : null;
        var excludeSet = spec.ExcludeOperations.Count > 0
            ? new HashSet<string>(spec.ExcludeOperations, StringComparer.OrdinalIgnoreCase)
            : null;

        foreach (var pathItem in paths.EnumerateObject())
        {
            var path = pathItem.Name;

            // 路径级 parameters 对该路径下所有操作生效（操作级同名同位置的覆盖它）
            var pathLevelParameters = pathItem.Value.TryGetProperty("parameters", out var sharedParams)
                ? sharedParams
                : (JsonElement?)null;

            foreach (var operation in pathItem.Value.EnumerateObject())
            {
                var method = operation.Name.ToUpperInvariant();

                // 仅处理标准 HTTP 方法
                if (!IsHttpMethod(method))
                {
                    continue;
                }

                var operationElement = operation.Value;

                // 获取 operationId
                var operationId = operationElement.TryGetProperty("operationId", out var opId)
                    ? opId.GetString()
                    : null;

                // 应用 Include/Exclude 过滤
                if (!ShouldIncludeOperation(operationId, includeSet, excludeSet))
                {
                    continue;
                }

                try
                {
                    var tool = CreateToolFromOperation(spec, root, baseUrl, path, method, operationElement, pathLevelParameters, operationId);
                    if (tool != null)
                    {
                        tools.Add(tool);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogDebug(ex,
                        "Failed to create tool for {Method} {Path} in spec '{SpecName}'",
                        method, path, spec.Name);
                }
            }
        }

        return tools;
    }

    /// <summary>
    /// 从单个 OpenAPI 操作创建 AITool
    /// </summary>
    private AITool? CreateToolFromOperation(
        OpenApiSpec spec,
        JsonElement root,
        string? baseUrl,
        string path,
        string method,
        JsonElement operation,
        JsonElement? pathLevelParameters,
        string? operationId)
    {
        // 生成工具名称：优先使用 operationId，否则使用 method_path 格式
        var toolName = !string.IsNullOrWhiteSpace(operationId)
            ? SanitizeToolName(operationId)
            : GenerateToolName(method, path);

        // 如果配置了规范名称前缀，防止跨规范重名
        var fullToolName = $"{spec.Name}_{toolName}";

        // 构建描述
        var description = BuildDescription(operation, method, path);

        // 收集参数：操作级优先，路径级补上操作级没有声明的（同名同位置）
        var parameters = new List<OpenApiParameter>();
        if (operation.TryGetProperty("parameters", out var paramsArray))
        {
            AddParameters(parameters, paramsArray, root);
        }
        if (pathLevelParameters.HasValue)
        {
            AddParameters(parameters, pathLevelParameters.Value, root);
        }

        // 请求体
        var hasRequestBody = operation.TryGetProperty("requestBody", out var requestBody);
        if (hasRequestBody)
        {
            var bodyParams = ParseRequestBody(OpenApiSchemaResolver.ResolveReference(requestBody, root), root);
            parameters.AddRange(bodyParams);
        }

        // 创建 HTTP 调用委托
        var capturedBaseUrl = baseUrl ?? string.Empty;
        var capturedPath = path;
        var capturedMethod = method;
        var capturedHeaders = new Dictionary<string, string>(spec.Headers);
        var capturedParameters = parameters.ToList();
        var capturedHasBody = hasRequestBody;
        var capturedHttpClientFactory = _httpClientFactory;
        var capturedLogger = _logger;

        // 创建调用委托
        async Task<object?> InvokeAsync(AIFunctionArguments arguments, CancellationToken ct)
        {
            var args = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            if (arguments != null)
            {
                foreach (var kv in arguments)
                {
                    args[kv.Key] = kv.Value;
                }
            }

            // 每次调用创建新 HttpClient（由 IHttpClientFactory 管理池化）
            var httpClient = capturedHttpClientFactory.CreateClient("Tnzi.AI.OpenApi");
            return await ExecuteHttpCallAsync(
                httpClient,
                capturedBaseUrl,
                capturedPath,
                capturedMethod,
                capturedHeaders,
                capturedParameters,
                capturedHasBody,
                args,
                capturedLogger,
                ct);
        }

        // 参数 schema 必须由解析出的参数构造：AIFunctionFactory 按委托签名生成 schema，
        // 而 (AIFunctionArguments, CancellationToken) 两个参数都被它特殊绑定、排除在 schema 之外，
        // 模型因此看到一个没有任何属性的对象，只会以 {} 调用
        return new OpenApiAIFunction(fullToolName, description, BuildToolSchema(capturedParameters), InvokeAsync);
    }

    /// <summary>
    /// 按解析出的参数构造工具的 JSON Schema：每个参数一个属性（同名时先出现的为准，与调用期按名取参同口径），
    /// 路径参数与必填参数进 <c>required</c>。
    /// </summary>
    internal static JsonElement BuildToolSchema(IReadOnlyList<OpenApiParameter> parameters)
    {
        var properties = new JsonObject();
        var required = new JsonArray();
        foreach (var parameter in parameters)
        {
            if (properties.ContainsKey(parameter.Name))
            {
                continue;
            }

            var schema = parameter.Schema.ValueKind == JsonValueKind.Object
                ? JsonNode.Parse(parameter.Schema.GetRawText())!.AsObject()
                : new JsonObject { ["type"] = "string" };
            if (!string.IsNullOrWhiteSpace(parameter.Description) && !schema.ContainsKey("description"))
            {
                schema["description"] = parameter.Description;
            }

            properties[parameter.Name] = schema;
            if (IsRequired(parameter))
            {
                required.Add(parameter.Name);
            }
        }

        var root = new JsonObject { ["type"] = "object", ["properties"] = properties };
        if (required.Count > 0)
        {
            root["required"] = required;
        }

        return JsonSerializer.SerializeToElement(root);
    }

    /// <summary>路径参数按 OpenAPI 规范恒为必填（缺了 URL 里会留下占位符）。</summary>
    private static bool IsRequired(OpenApiParameter parameter) => parameter.Required || parameter.In == "path";

    private static void AddParameters(List<OpenApiParameter> parameters, JsonElement parameterArray, JsonElement root)
    {
        if (parameterArray.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        foreach (var param in parameterArray.EnumerateArray())
        {
            var paramObj = ParseParameter(OpenApiSchemaResolver.ResolveReference(param, root), root);
            if (paramObj != null && !parameters.Any(p => p.Name == paramObj.Name && p.In == paramObj.In))
            {
                parameters.Add(paramObj);
            }
        }
    }

    /// <summary>
    /// OpenAPI 操作对应的工具：schema 来自解析出的参数，调用委托给 <see cref="ExecuteHttpCallAsync"/>。
    /// </summary>
    private sealed class OpenApiAIFunction(
        string name,
        string description,
        JsonElement jsonSchema,
        Func<AIFunctionArguments, CancellationToken, Task<object?>> invoke) : AIFunction
    {
        public override string Name => name;

        public override string Description => description;

        public override JsonElement JsonSchema => jsonSchema;

        protected override async ValueTask<object?> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
            => await invoke(arguments, cancellationToken);
    }

    /// <summary>
    /// 执行 HTTP 调用
    /// </summary>
    public static async Task<string> ExecuteHttpCallAsync(
        HttpClient httpClient,
        string baseUrl,
        string path,
        string method,
        Dictionary<string, string> headers,
        List<OpenApiParameter> parameters,
        bool hasBody,
        IDictionary<string, object?> args,
        ILogger logger,
        CancellationToken ct)
    {
        // 缺必填参数时不发请求：带着 {占位符} 的 URL 或缺字段的请求体只会换来一个让模型更难理解的远端错误
        var missing = parameters
            .Where(p => IsRequired(p) && (!args.TryGetValue(p.Name, out var v) || v == null))
            .Select(p => p.Name)
            .Distinct()
            .ToList();
        if (missing.Count > 0)
        {
            return JsonSerializer.Serialize(new
            {
                error = true,
                message = $"Missing required parameter(s): {string.Join(", ", missing)}. Call the tool again with these arguments."
            });
        }

        try
        {
            // 构建 URL：替换路径参数、添加查询参数
            var resolvedPath = path;
            var queryParams = new List<string>();

            foreach (var param in parameters)
            {
                if (!args.TryGetValue(param.Name, out var value) || value == null)
                {
                    continue;
                }

                var valueStr = Convert.ToString(value) ?? string.Empty;

                switch (param.In)
                {
                    case "path":
                        resolvedPath = resolvedPath.Replace($"{{{param.Name}}}", Uri.EscapeDataString(valueStr));
                        break;
                    case "query":
                        queryParams.Add($"{Uri.EscapeDataString(param.Name)}={Uri.EscapeDataString(valueStr)}");
                        break;
                }
            }

            var url = $"{baseUrl.TrimEnd('/')}{resolvedPath}";
            if (queryParams.Count > 0)
            {
                url += "?" + string.Join("&", queryParams);
            }

            // 构建请求
            var request = new HttpRequestMessage(new HttpMethod(method), url);

            // 设置请求头
            foreach (var (key, headerValue) in headers)
            {
                request.Headers.TryAddWithoutValidation(key, headerValue);
            }

            // 设置请求体（仅对含 body 参数的操作）
            if (hasBody)
            {
                // 非对象 schema（数组、标量、组合）整体作为一个参数：它的值就是请求体本身，不再包一层 {"body": ...}
                var wholeBody = parameters.FirstOrDefault(p => p.In == "body" && p.IsWholeBody);
                if (wholeBody != null)
                {
                    if (args.TryGetValue(wholeBody.Name, out var bodyValue) && bodyValue != null)
                    {
                        request.Content = new StringContent(JsonSerializer.Serialize(bodyValue), Encoding.UTF8, "application/json");
                    }
                }
                else
                {
                    var bodyArgs = new Dictionary<string, object?>();
                    foreach (var param in parameters.Where(p => p.In == "body"))
                    {
                        if (args.TryGetValue(param.Name, out var value))
                        {
                            bodyArgs[param.Name] = value;
                        }
                    }

                    if (bodyArgs.Count > 0)
                    {
                        var bodyJson = JsonSerializer.Serialize(bodyArgs);
                        request.Content = new StringContent(bodyJson, Encoding.UTF8, "application/json");
                    }
                }
            }

            var response = await httpClient.SendAsync(request, ct);
            var responseBody = await response.Content.ReadAsStringAsync(ct);

            if (!response.IsSuccessStatusCode)
            {
                return JsonSerializer.Serialize(new
                {
                    error = true,
                    statusCode = (int)response.StatusCode,
                    message = responseBody
                });
            }

            return responseBody;
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "OpenAPI HTTP call failed: {Method} {Path}", method, path);
            return JsonSerializer.Serialize(new
            {
                error = true,
                message = $"HTTP call failed: {ex.Message}"
            });
        }
    }

    /// <summary>
    /// 提取 OpenAPI 文档的基础 URL
    /// </summary>
    private static string? ExtractBaseUrl(JsonElement root)
    {
        if (root.TryGetProperty("servers", out var servers))
        {
            foreach (var server in servers.EnumerateArray())
            {
                if (server.TryGetProperty("url", out var url))
                {
                    return url.GetString();
                }
            }
        }

        return null;
    }

    /// <summary>
    /// 解析单个参数（参数本身的 <c>$ref</c> 已由调用方解开；schema 内的 <c>$ref</c> 在这里内联）
    /// </summary>
    private static OpenApiParameter? ParseParameter(JsonElement param, JsonElement root)
    {
        var name = param.TryGetProperty("name", out var nameEl) ? nameEl.GetString() : null;
        var location = param.TryGetProperty("in", out var inEl) ? inEl.GetString() : null;

        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(location))
        {
            return null;
        }

        // 仅支持 path 和 query 参数
        if (location != "path" && location != "query")
        {
            return null;
        }

        var required = param.TryGetProperty("required", out var reqEl) && reqEl.GetBoolean();
        var description = param.TryGetProperty("description", out var descEl) ? descEl.GetString() : null;

        // 获取 schema
        var schema = param.TryGetProperty("schema", out var schemaEl)
            ? OpenApiSchemaResolver.Inline(schemaEl, root)
            : CreateDefaultStringSchema();

        return new OpenApiParameter
        {
            Name = name!,
            In = location!,
            Required = required,
            Description = description,
            Schema = schema
        };
    }

    /// <summary>
    /// 解析请求体为参数列表
    /// </summary>
    private static List<OpenApiParameter> ParseRequestBody(JsonElement requestBody, JsonElement root)
    {
        var parameters = new List<OpenApiParameter>();

        if (!requestBody.TryGetProperty("content", out var content))
        {
            return parameters;
        }

        // 优先处理 application/json
        if (content.TryGetProperty("application/json", out var jsonContent)
            && jsonContent.TryGetProperty("schema", out var rawSchema))
        {
            // 先内联 $ref：最常见的写法就是 "schema": { "$ref": "#/components/schemas/X" }，
            // 不解开就看不到 properties，整个请求体会被当成一个不透明参数
            var schemaElement = OpenApiSchemaResolver.Inline(rawSchema, root);

            // 如果 schema 是 object 类型且有 properties，提取每个属性作为参数
            if (schemaElement.ValueKind == JsonValueKind.Object && schemaElement.TryGetProperty("properties", out var properties))
            {
                var requiredSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (schemaElement.TryGetProperty("required", out var requiredArray))
                {
                    foreach (var req in requiredArray.EnumerateArray())
                    {
                        var reqName = req.GetString();
                        if (reqName != null)
                        {
                            requiredSet.Add(reqName);
                        }
                    }
                }

                foreach (var prop in properties.EnumerateObject())
                {
                    var description = prop.Value.TryGetProperty("description", out var descEl)
                        ? descEl.GetString()
                        : null;

                    parameters.Add(new OpenApiParameter
                    {
                        Name = prop.Name,
                        In = "body",
                        Required = requiredSet.Contains(prop.Name),
                        Description = description,
                        Schema = prop.Value
                    });
                }
            }
            else
            {
                // 非 object schema，作为单一 body 参数：调用时它的值就是整个请求体
                parameters.Add(new OpenApiParameter
                {
                    Name = "body",
                    In = "body",
                    Required = requestBody.TryGetProperty("required", out var reqEl) && reqEl.ValueKind == JsonValueKind.True,
                    Description = "Request body",
                    Schema = schemaElement,
                    IsWholeBody = true
                });
            }
        }

        return parameters;
    }

    /// <summary>
    /// 创建默认字符串 Schema
    /// </summary>
    private static JsonElement CreateDefaultStringSchema()
    {
        var json = JsonSerializer.Serialize(new { type = "string" });
        return JsonDocument.Parse(json).RootElement.Clone();
    }

    /// <summary>
    /// 构建工具描述
    /// </summary>
    private static string BuildDescription(JsonElement operation, string method, string path)
    {
        var parts = new List<string>();

        if (operation.TryGetProperty("summary", out var summary))
        {
            var summaryText = summary.GetString();
            if (!string.IsNullOrWhiteSpace(summaryText))
            {
                parts.Add(summaryText);
            }
        }

        if (operation.TryGetProperty("description", out var desc))
        {
            var descText = desc.GetString();
            if (!string.IsNullOrWhiteSpace(descText))
            {
                parts.Add(descText);
            }
        }

        if (parts.Count == 0)
        {
            parts.Add($"{method} {path}");
        }

        return string.Join(" - ", parts);
    }

    /// <summary>
    /// 清理工具名称（移除非法字符）
    /// </summary>
    public static string SanitizeToolName(string name)
    {
        // 替换非字母数字和下划线的字符为下划线
        var sanitized = NonAlphanumericRegex().Replace(name, "_");
        // 移除连续下划线
        sanitized = MultipleUnderscoreRegex().Replace(sanitized, "_");
        // 移除首尾下划线
        return sanitized.Trim('_');
    }

    /// <summary>
    /// 从方法和路径生成工具名称
    /// </summary>
    public static string GenerateToolName(string method, string path)
    {
        // 将路径中的 / 和 {} 转换为有意义的名称
        var pathPart = path
            .Replace("/", "_")
            .Replace("{", "by_")
            .Replace("}", "");

        return SanitizeToolName($"{method.ToLowerInvariant()}{pathPart}");
    }

    /// <summary>
    /// 判断是否为标准 HTTP 方法
    /// </summary>
    private static bool IsHttpMethod(string method)
    {
        return method is "GET" or "POST" or "PUT" or "PATCH" or "DELETE" or "HEAD" or "OPTIONS";
    }

    /// <summary>
    /// 判断操作是否应被包含
    /// </summary>
    public static bool ShouldIncludeOperation(
        string? operationId,
        HashSet<string>? includeSet,
        HashSet<string>? excludeSet)
    {
        // IncludeOperations 优先：若配置了 Include 列表，只包含列表中的操作
        if (includeSet is { Count: > 0 })
        {
            return !string.IsNullOrWhiteSpace(operationId) && includeSet.Contains(operationId);
        }

        // ExcludeOperations：若配置了 Exclude 列表，排除列表中的操作
        if (excludeSet is { Count: > 0 })
        {
            return string.IsNullOrWhiteSpace(operationId) || !excludeSet.Contains(operationId);
        }

        // 未配置过滤条件，包含所有操作
        return true;
    }

    [GeneratedRegex(@"[^a-zA-Z0-9_]")]
    private static partial Regex NonAlphanumericRegex();

    [GeneratedRegex(@"_+")]
    private static partial Regex MultipleUnderscoreRegex();
}

/// <summary>
/// OpenAPI 参数模型
/// </summary>
[ExperimentalApi(Reason = "OpenAPI tool generation is evolving")]
public class OpenApiParameter
{
    /// <summary>
    /// 参数名称
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 参数位置：path、query、body
    /// </summary>
    public string In { get; set; } = string.Empty;

    /// <summary>
    /// 是否必填
    /// </summary>
    public bool Required { get; set; }

    /// <summary>
    /// 参数描述
    /// </summary>
    public string? Description { get; set; }

    /// <summary>
    /// 参数 JSON Schema
    /// </summary>
    public JsonElement Schema { get; set; }

    /// <summary>
    /// 是否代表整个请求体（请求体 schema 不是带 properties 的对象时）：调用时它的值原样作为请求体发送，
    /// 而不是作为请求体对象的一个字段
    /// </summary>
    public bool IsWholeBody { get; set; }
}
