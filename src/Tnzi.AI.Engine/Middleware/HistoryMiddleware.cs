namespace Tnzi.AI.Engine.Middleware;

/// <summary>
/// 历史中间件 - Before: 自动创建线程 + 加载对话历史, After: 保存用户消息和助手回复
/// </summary>
public class HistoryMiddleware : IAiMiddleware
{
    private readonly IAgentThreadInternalService _threadService;
    private readonly IOptionsMonitor<AIOptions> _options;
    private readonly ILogger<HistoryMiddleware> _logger;

    public int Order => AiMiddlewareOrders.History;

    public HistoryMiddleware(
        IAgentThreadInternalService threadService,
        IOptionsMonitor<AIOptions> options,
        ILogger<HistoryMiddleware> logger)
    {
        _threadService = Check.NotNull(threadService);
        _options = Check.NotNull(options);
        _logger = Check.NotNull(logger);
    }

    public async Task<AgentRunResult> InvokeAsync(AiMiddlewareContext context, AiMiddlewareDelegate next, CancellationToken cancellationToken = default)
    {
        // 临时运行（评估用例）：不建线程、不读历史、不落库
        if (context.Request.Ephemeral)
        {
            return await next(context, cancellationToken);
        }

        // Before: 自动创建线程（如果 ThreadId 为 null）
        await EnsureThreadAsync(context, cancellationToken);

        var threadId = context.Request.ThreadId;

        await PrepareHistoryAsync(context, threadId, cancellationToken);

        // 执行下游管道
        var result = await next(context, cancellationToken);

        // 确保结果携带 ThreadId
        if (threadId != null && result.ThreadId == null)
        {
            result = result.CloneWith(threadId: threadId);
        }

        // After: 保存消息（被拒绝/配额不足时不保存，避免将失败内容写入历史）
        if (threadId != null && ShouldPersistResult(result.FinishReason))
        {
            try
            {
                Guid? userMessageId = null;
                Guid? assistantMessageId = null;

                // 保存用户消息：落库的是模型实际收到的文本（守卫改写之后；带内容块时是其中的文本块），
                // 而不是 Request.UserMessage，否则下一轮把历史读回来时，模型会看到这一轮被脱敏掉的原文
                var userTurnText = UserTurn.EffectiveText(context);
                if (!string.IsNullOrWhiteSpace(userTurnText))
                {
                    var preGenUserId = SequentialGuid.NewGuid();
                    userMessageId = context.Request.ClientMessageId is { } clientMessageId
                        ? await _threadService.SaveUserMessageWithClientIdAsync(
                            threadId.Value, userTurnText, context.Request.TurnMetadata, clientMessageId, messageId: preGenUserId,
                            sentAt: context.Request.SentAt, ct: cancellationToken)
                        : context.Request.TurnMetadata is { Count: > 0 } || context.Request.SentAt is not null
                        ? await _threadService.SaveUserMessageAsync(
                            threadId.Value, userTurnText, context.Request.TurnMetadata, messageId: preGenUserId,
                            sentAt: context.Request.SentAt, ct: cancellationToken)
                        : await _threadService.SaveMessageAsync(
                            threadId.Value,
                            "user",
                            userTurnText,
                            messageId: preGenUserId,
                            ct: cancellationToken);
                }

                // 保存助手回复
                if (!string.IsNullOrEmpty(result.Response))
                {
                    var usageJson = result.Usage != null
                        ? JsonSerializer.Serialize(result.Usage)
                        : null;

                    var preGenAssistantId = SequentialGuid.NewGuid();
                    assistantMessageId = await _threadService.SaveMessageAsync(
                        threadId.Value,
                        "assistant",
                        result.Response,
                        usage: usageJson,
                        messageId: preGenAssistantId,
                        ct: cancellationToken);
                }

                // Surface persisted IDs to upstream consumers via the AgentRunResult.
                // AsyncLocal cannot back-propagate writes to the caller, so we attach the
                // ids directly on the result that flows back up the middleware stack.
                if ((userMessageId is { } uid && uid != Guid.Empty) ||
                    (assistantMessageId is { } aid && aid != Guid.Empty))
                {
                    result = result.CloneWith(
                        userMessageId: userMessageId,
                        assistantMessageId: assistantMessageId);
                }

                _logger.LogDebug("Persisted messages for thread {ThreadId}", threadId);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to persist messages for thread {ThreadId}", threadId);
            }
        }

        return result;
    }

    public async IAsyncEnumerable<AgentStreamChunk> InvokeStreamingAsync(AiMiddlewareContext context, AiStreamingMiddlewareDelegate next, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        // 临时运行（评估用例）：不建线程、不读历史、不落库
        if (context.Request.Ephemeral)
        {
            await foreach (var chunk in next(context, cancellationToken).WithCancellation(cancellationToken))
            {
                yield return chunk;
            }
            yield break;
        }

        // Before: 自动创建线程（如果 ThreadId 为 null）
        await EnsureThreadAsync(context, cancellationToken);

        var threadId = context.Request.ThreadId;

        await PrepareHistoryAsync(context, threadId, cancellationToken);

        // 收集流式响应文本和工具调用详情
        var responseBuilder = new StringBuilder();
        var toolCallDetails = new List<ToolCallDetail>();
        // 每个 chunk 的 Usage 是一次 LLM 调用的增量（StreamUsage 口径），消息上记的是这一轮的总和
        TokenUsageDto? totalUsage = null;
        string? lastFinishReason = null;
        var afterToolCall = false;
        Guid? preGenUserMessageId = null;
        Guid? preGenAssistantMessageId = null;

        await foreach (var chunk in next(context, cancellationToken))
        {
            // 追踪工具调用状态，用于检测 provider 在 tool call 后注入 \n\n 的问题
            var isToolCallChunk = chunk.IsToolCall || chunk.ToolCalls is { Count: > 0 };
            if (isToolCallChunk)
            {
                afterToolCall = true;
            }

            if (chunk.Text != null)
            {
                var text = chunk.Text;

                // Fix streaming token fracture: some providers (e.g., DeepSeek) insert
                // \n\n before each token after tool calls. Detect and replace with space.
                // 仅在 tool call 后的纯文本 chunk 触发，避免误清理正常的段落换行。
                if (afterToolCall && !isToolCallChunk
                    && text.StartsWith("\n\n") && responseBuilder.Length > 0
                    && responseBuilder[^1] != '\n')
                {
                    var trimmed = text.AsSpan(2).TrimStart().ToString();
                    // Avoid double space when the previous token already ends with whitespace
                    text = responseBuilder[^1] == ' ' ? trimmed : " " + trimmed;
                    chunk.Text = text;
                }
                else if (afterToolCall && !isToolCallChunk && !text.StartsWith("\n\n"))
                {
                    // 纯文本 chunk 不以 \n\n 开头 → 正常文本流恢复，重置状态
                    afterToolCall = false;
                }

                responseBuilder.Append(text);
            }
            if (chunk.ToolCalls is { Count: > 0 })
            {
                toolCallDetails.AddRange(chunk.ToolCalls);
            }
            totalUsage = StreamUsage.Add(totalUsage, chunk.Usage);
            if (chunk.FinishReason != null)
            {
                // Pre-generate persisted message ids on the first terminal chunk so the
                // streaming consumer (ChatService -> SSE) can lift them onto the early
                // IsDone event before the after-block writes to the database.
                if (lastFinishReason == null
                    && threadId != null
                    && ShouldPersistResult(chunk.FinishReason))
                {
                    if (!string.IsNullOrWhiteSpace(UserTurn.EffectiveText(context)))
                    {
                        preGenUserMessageId = SequentialGuid.NewGuid();
                    }
                    // 只有确实有助手文本要落库时才预生成 id：空响应时 after 块不会写助手消息，
                    // 提前盖章会让客户端拿到一个查不到的 assistantMessageId（反馈接口 404）。
                    // chunk.Text 已在本轮循环上方追加进 responseBuilder，含终止 chunk 自带的文本。
                    if (responseBuilder.Length > 0)
                    {
                        preGenAssistantMessageId = SequentialGuid.NewGuid();
                    }
                }
                lastFinishReason = chunk.FinishReason;
            }
            // Stamp the ids onto the chunk. AsyncLocal writes inside an async iterator do
            // not flow back to the calling iterator across yield boundaries (each
            // MoveNextAsync forks the EC), so chunk-borne is the only reliable handoff.
            if (chunk.FinishReason != null)
            {
                if (preGenUserMessageId.HasValue) chunk.UserMessageId = preGenUserMessageId;
                if (preGenAssistantMessageId.HasValue) chunk.AssistantMessageId = preGenAssistantMessageId;
            }
            yield return chunk;
        }

        // After: 保存消息（被拒绝/配额不足时不保存，避免将失败内容写入历史）
        // 使用 CancellationToken.None：流式结束后客户端可能已断开（token 已取消），
        // 但消息持久化必须完成，否则对话历史会丢失
        if (threadId != null && ShouldPersistResult(lastFinishReason))
        {
            try
            {
                // 与非流式路径同一口径：模型实际收到的文本
                var userTurnText = UserTurn.EffectiveText(context);
                if (!string.IsNullOrWhiteSpace(userTurnText))
                {
                    var userId = preGenUserMessageId ?? SequentialGuid.NewGuid();
                    if (context.Request.ClientMessageId is { } clientMessageId)
                    {
                        await _threadService.SaveUserMessageWithClientIdAsync(
                            threadId.Value, userTurnText, context.Request.TurnMetadata, clientMessageId, messageId: userId,
                            sentAt: context.Request.SentAt, ct: CancellationToken.None);
                    }
                    else if (context.Request.TurnMetadata is { Count: > 0 } || context.Request.SentAt is not null)
                    {
                        await _threadService.SaveUserMessageAsync(
                            threadId.Value, userTurnText, context.Request.TurnMetadata, messageId: userId,
                            sentAt: context.Request.SentAt, ct: CancellationToken.None);
                    }
                    else
                    {
                        await _threadService.SaveMessageAsync(
                            threadId.Value, "user", userTurnText, messageId: userId, ct: CancellationToken.None);
                    }
                }

                var response = responseBuilder.ToString();
                if (!string.IsNullOrEmpty(response))
                {
                    var usageJson = totalUsage != null
                        ? JsonSerializer.Serialize(totalUsage)
                        : null;
                    var toolCallsJson = toolCallDetails.Count > 0
                        ? JsonSerializer.Serialize(toolCallDetails)
                        : null;

                    var assistantId = preGenAssistantMessageId ?? SequentialGuid.NewGuid();
                    await _threadService.SaveMessageAsync(
                        threadId.Value, "assistant", response, toolCalls: toolCallsJson, usage: usageJson, messageId: assistantId, ct: CancellationToken.None);
                }

                _logger.LogDebug("Persisted streaming messages for thread {ThreadId}", threadId);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to persist streaming messages for thread {ThreadId}", threadId);
            }
        }
    }

    /// <summary>
    /// Before 阶段共享前置：加载对话历史 → 修补悬挂 tool call → 应用工具结果预算。
    /// 流式与非流式路径行为必须一致，故收口到同一个方法。
    /// </summary>
    private async Task PrepareHistoryAsync(AiMiddlewareContext context, Guid? threadId, CancellationToken cancellationToken)
    {
        if (threadId == null) return;

        try
        {
            var maxLoaded = _options.CurrentValue.History.Store.MaxLoadedMessages;
            var history = await _threadService.GetMessageHistoryAsync(threadId.Value, limit: maxLoaded, ct: cancellationToken);
            if (history.Count > 0)
            {
                // 将历史消息插入到 Messages 前面
                context.Messages.InsertRange(0, history);
                _logger.LogDebug("Loaded {Count} history messages for thread {ThreadId}", history.Count, threadId);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to load history for thread {ThreadId}", threadId);
        }

        // Patch dangling tool calls (from user interruption)
        var patched = PatchDanglingToolCalls(context.Messages);
        if (!ReferenceEquals(patched, context.Messages))
        {
            context.Messages.Clear();
            context.Messages.AddRange(patched);
            _logger.LogDebug("Patched dangling tool calls in thread {ThreadId}", threadId);
        }

        ApplyToolResultBudget(context.Messages, threadId);
    }

    /// <summary>
    /// Scans messages for FunctionCallContent without matching FunctionResultContent.
    /// Injects synthetic error results for dangling calls (e.g., from user interruption).
    /// </summary>
    public static List<ChatMessage> PatchDanglingToolCalls(List<ChatMessage> messages)
    {
        // Collect all existing result call IDs
        var existingResultIds = new HashSet<string>();
        foreach (var msg in messages)
        {
            foreach (var content in msg.Contents)
            {
                if (content is FunctionResultContent frc)
                    existingResultIds.Add(frc.CallId);
            }
        }

        // Find dangling calls and track insertion points
        var patches = new List<(int InsertAfterIndex, List<FunctionResultContent> Results)>();

        for (var i = 0; i < messages.Count; i++)
        {
            var msg = messages[i];
            if (msg.Role != ChatRole.Assistant) continue;

            var danglingResults = new List<FunctionResultContent>();
            foreach (var content in msg.Contents)
            {
                if (content is FunctionCallContent fc && !existingResultIds.Contains(fc.CallId))
                {
                    danglingResults.Add(new FunctionResultContent(
                        fc.CallId,
                        "[Tool call was interrupted and did not return a result.]"));
                    existingResultIds.Add(fc.CallId); // Prevent duplicates
                }
            }

            if (danglingResults.Count > 0)
                patches.Add((i, danglingResults));
        }

        if (patches.Count == 0)
            return messages;

        // Build patched list with synthetic results inserted after each dangling assistant message
        var patched = new List<ChatMessage>(messages.Count + patches.Sum(p => p.Results.Count));
        var patchIndex = 0;

        for (var i = 0; i < messages.Count; i++)
        {
            patched.Add(messages[i]);

            if (patchIndex < patches.Count && patches[patchIndex].InsertAfterIndex == i)
            {
                foreach (var result in patches[patchIndex].Results)
                {
                    patched.Add(new ChatMessage(ChatRole.Tool, [result]));
                }
                patchIndex++;
            }
        }

        return patched;
    }

    /// <summary>
    /// 截断超限的工具结果（不可变 - 返回新列表，不修改原消息）。
    /// 借鉴 Claude Code maybePersistLargeToolResult。
    /// </summary>
    public static List<ChatMessage> TruncateLargeToolResults(
        List<ChatMessage> messages, int maxChars, int previewChars)
    {
        // 单次遍历：检测 + 构建新列表
        List<ChatMessage>? result = null;
        for (var i = 0; i < messages.Count; i++)
        {
            var msg = messages[i];
            var needsTruncation = false;
            foreach (var c in msg.Contents)
            {
                if (c is FunctionResultContent frc && frc.Result is string s && s.Length > maxChars)
                {
                    needsTruncation = true;
                    break;
                }
            }

            if (!needsTruncation)
            {
                result?.Add(msg);
                continue;
            }

            // 首次发现超限时，创建结果列表并回填之前的消息
            if (result == null)
            {
                result = new List<ChatMessage>(messages.Count);
                for (var j = 0; j < i; j++) result.Add(messages[j]);
            }

            // 创建新消息（不可变原则）
            var newContents = msg.Contents.Select<AIContent, AIContent>(c =>
                c is FunctionResultContent frc && frc.Result is string text && text.Length > maxChars
                    ? new FunctionResultContent(frc.CallId,
                        $"{text.FitToLength(previewChars)}\n\n[truncated: original {text.Length:N0} chars]")
                    : c).ToList();
            result.Add(new ChatMessage(msg.Role, newContents));
        }

        return result ?? messages;
    }

    private void ApplyToolResultBudget(List<ChatMessage> messages, Guid? threadId)
    {
        var budgetOptions = _options.CurrentValue.ToolResultBudget;
        if (!budgetOptions.Enabled)
        {
            return;
        }

        var truncated = TruncateLargeToolResults(messages, budgetOptions.MaxResultChars, budgetOptions.PreviewChars);
        if (!ReferenceEquals(truncated, messages))
        {
            messages.Clear();
            messages.AddRange(truncated);
            _logger.LogDebug("Truncated large tool results in thread {ThreadId}", threadId);
        }
    }

    /// <summary>
    /// 解析本轮的线程：<c>ThreadId</c> 为 null 时新建，非 null 时<b>校验归属</b>后复用。
    /// </summary>
    /// <remarks>
    /// <para>
    /// ★ 这里<b>不能</b>因为 <c>ThreadId</c> 已有值就早退。<c>ThreadId</c> 是客户端完全可控的
    /// 对象引用（<c>ChatRequestDto.ThreadId</c> 直接来自请求体），而归属校验的唯一所在地就是
    /// <c>IAgentThreadInternalService.GetOrCreateThreadAsync</c>（比对 <c>CreatorId</c>，不匹配一律 404）。
    /// 早退等于「客户端给了 id 就不查了」：拿到他人 threadId 即可读出其全部历史
    /// （<c>LoadHistoryAsync</c> 的谓词只有 <c>m.ThreadId == threadId</c>），
    /// 并把本轮问答<b>写进他人的线程</b>。
    /// </para>
    /// <para>
    /// <c>SaveMessageAsync</c> 的注释写着「调用方必须已经安排好归属/租户对齐」——
    /// 调用方正是不满足这条契约的那个。
    /// </para>
    /// <para>
    /// 边界：未认证上下文（Gateway / MCP 等无用户的入站路径）下 <c>CurrentUser?.Id</c> 为 null，
    /// 归属判定按既有语义跳过。收紧那条属于另一处设计决定，不在本次修复范围内。
    /// </para>
    /// <para>
    /// 2026-09-12 起解析通常已由 <see cref="ThreadResolutionMiddleware"/>（Order 40）完成 —— 那是让 ThreadData / Sandbox
    /// 在首轮就拿到线程的唯一办法；这里只在它没装（自定义管线）时兜底。唯一允许跳过的依据是那个中间件留下的标记，
    /// 而不是「<c>ThreadId</c> 已有值」—— 后者正是上一段说的那个洞。
    /// </para>
    /// </remarks>
    private Task EnsureThreadAsync(AiMiddlewareContext context, CancellationToken ct)
        => ThreadResolutionMiddleware.ResolveAsync(_threadService, context, _logger, ct);

    private static bool ShouldPersistResult(string? finishReason) => FinishReasons.EndsWithAnswer(finishReason);
}
