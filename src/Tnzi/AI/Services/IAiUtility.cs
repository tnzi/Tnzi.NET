namespace Tnzi.AI.Services;

/// <summary>
/// 轻量级 AI 调用契约 —— 一次性的「系统提示词 + 用户消息（可带图片）→ 文本」，
/// 不涉及工具、技能、会话历史、中间件管线。
/// </summary>
/// <remarks>
/// ★本契约与其默认实现位于框架核心（<c>Tnzi</c> 程序集），**无需加载任何 AI 模块**：
/// 只要在 <c>AI:Providers</c> 下配置了提供商，注入本接口即可调用 LLM，
/// 不会引入任何实体表、控制器或权限码。
/// <para>
/// 默认实现 <c>OpenAiCompatibleAiUtility</c> 直接走 OpenAI 兼容的
/// <c>/chat/completions</c> 端点，零第三方 SDK 依赖，覆盖 OpenAI / DeepSeek / Kimi /
/// GLM / MiniMax / 通义 / Ollama / vLLM 等绝大多数提供商。
/// 加载 <c>Tnzi.AI</c> 模块后，实现会被替换为基于 <c>Microsoft.Extensions.AI</c> 的版本，
/// 从而支持原生 Anthropic 协议、思考内容、降级链等能力 —— 本接口的语义不变。
/// </para>
/// <para>
/// 需要工具调用、多轮会话、Agent 编排时，改用 <c>Tnzi.AI</c> 的 <c>ITnziAiClient</c>
/// 或 <c>IAgentRuntime</c>。
/// </para>
/// </remarks>
[ExperimentalApi(Reason = "AI abstractions are evolving")]
public interface IAiUtility
{
    /// <summary>
    /// 此刻有没有可用的提供商 —— 调用方据此决定「要不要把 AI 入口显示出来」。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 存在的理由是「显示了按钮、点了没反应」这类失败：<see cref="ExecuteAsync"/> 在没有
    /// 可用提供商时返回 <see langword="null"/>，与「调用失败」不可区分，调用方无法据此
    /// 提前把入口藏起来。同一考量见 <see cref="Tnzi.Documents.IDocumentConverter.IsAvailable"/>。
    /// </para>
    /// <para>
    /// 回答的口径与 <see cref="ExecuteAsync"/> 不带 <see cref="AiUtilityCallOptions.Provider"/> 时解析提供商的口径相同：
    /// 核心的默认实现只认 <c>AI:Providers</c>（已启用且拿得到 API Key 的那一个）；加载 <c>Tnzi.AI</c> 后
    /// 按 <c>AI:DefaultProvider</c> 经 <c>IChatClientFactory</c> 解析，管理端登记在数据库里的提供商同样计入。
    /// 属性是同步的，实现必须便宜（缓存或内存查找），且在解析失败时答 <see langword="false"/> 而不是抛异常。
    /// </para>
    /// <para>
    /// 它不保证下一次调用一定成功（网络、配额、提供商故障照样会让 <see cref="ExecuteAsync"/> 返回 <see langword="null"/>），
    /// 只保证答 <see langword="false"/> 时调用必然拿不到提供商。调用方自带提供商时不必问它。
    /// </para>
    /// <para>默认 <see langword="true"/>：自带凭据、无需配置的自定义实现无需覆盖。</para>
    /// </remarks>
    bool IsAvailable => true;

    /// <summary>
    /// 执行一次简单的 AI 请求
    /// </summary>
    /// <param name="systemPrompt">系统提示词</param>
    /// <param name="userMessage">用户消息</param>
    /// <param name="options">单次调用覆盖选项</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>AI 回复文本；未配置提供商（或自带的提供商不合法）或调用失败时返回 <see langword="null"/></returns>
    /// <remarks>
    /// ⚠️ <b>输出长度有上限</b>：默认 4096 个 token（<c>AI:Utility:MaxTokens</c>）。超过上限的回答会被<b>静默截断</b>
    /// （不报错、不抛异常，只是话没说完）；需要更长的输出时调高该配置，或用
    /// <see cref="Options.AiUtilityCallOptions.MaxTokens"/> 单次覆盖。标题生成、分类这类极短输出的调用点自己传小值。
    /// <para>
    /// 凭据不在配置里时，用 <see cref="Options.AiUtilityCallOptions.Provider"/> 随本次调用传入提供商，
    /// 完全绕过 <c>AI:Providers</c>；所有实现都必须遵守它（不缓存、不记录其密钥）。
    /// </para>
    /// </remarks>
    Task<string?> ExecuteAsync(
        string systemPrompt,
        string userMessage,
        AiUtilityCallOptions? options = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 同 <see cref="ExecuteAsync"/>，但返回完整结果：停止原因、token 用量、实际的提供商与模型。
    /// </summary>
    /// <returns>未配置提供商或调用失败时返回 <see langword="null"/>，与 <see cref="ExecuteAsync"/> 同一口径。</returns>
    /// <remarks>
    /// 需要分辨「被截断」「模型没按要求回答」或要按用户计量这次调用的调用方用它。
    /// 框架的两个实现都从提供商的响应里报出停止原因、用量、提供商与模型。
    /// 接口的默认实现只包一层 <see cref="ExecuteAsync"/>（停止原因为 <see cref="AiUtilityFinishReason.Unknown"/>、用量为 null），
    /// 那是给自定义实现兜底的，能报出这些的实现应覆盖它。
    /// </remarks>
    async Task<AiUtilityResponse?> ExecuteForResponseAsync(
        string systemPrompt,
        string userMessage,
        AiUtilityCallOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var text = await ExecuteAsync(systemPrompt, userMessage, options, cancellationToken);
        return string.IsNullOrEmpty(text) ? null : new AiUtilityResponse { Text = text, Model = options?.Model };
    }

    /// <summary>
    /// 这个实现能不能执行 <see cref="ExecuteWithImagesAsync"/>。
    /// </summary>
    /// <remarks>
    /// 回答的是<b>实现</b>的能力，不是某个模型的：答 <see langword="true"/> 时图片一定按内容部件发出去，
    /// 模型本身不收图片时由提供商以 4xx 拒绝（调用返回 <see langword="null"/> 并记 Warning），不会被静默丢掉。
    /// 框架的两个实现（核心的 <c>OpenAiCompatibleAiUtility</c> 与 <c>Tnzi.AI</c> 的 <c>AiUtilityService</c>）都答 <see langword="true"/>。
    /// <para>默认 <see langword="false"/>：没覆盖 <see cref="ExecuteWithImagesAsync"/> 的自定义实现据此被识别出来。</para>
    /// </remarks>
    bool SupportsImageInput => false;

    /// <summary>
    /// 同 <see cref="ExecuteForResponseAsync"/>，但用户这一轮由文本加一张或多张图片组成 —— 例如扫描件、传真按页栅格化出的 PNG。
    /// </summary>
    /// <param name="systemPrompt">系统提示词</param>
    /// <param name="userMessage">用户消息的文本部分（指令），排在图片之前</param>
    /// <param name="images">按顺序跟在文本后面的图片，至少一张</param>
    /// <param name="options">单次调用覆盖选项，与 <see cref="ExecuteAsync"/> 同一口径（模型、输出上限、温度、自带提供商）</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>
    /// 与 <see cref="ExecuteForResponseAsync"/> 同一口径：未配置提供商或调用失败（含提供商因图片过大、格式不收、模型不支持视觉而拒绝）时返回 <see langword="null"/>；
    /// 模型答了但没给文本时返回 <see cref="AiUtilityResponse.Text"/> 为空串的结果，停止原因照实报。
    /// </returns>
    /// <exception cref="ArgumentException">提示词为空、<paramref name="images"/> 为空或含不合法的图片（见 <see cref="AiUtilityImage.GetValidationError"/>）。</exception>
    /// <exception cref="NotSupportedException">实现不支持图片输入（<see cref="SupportsImageInput"/> 为 <see langword="false"/>）。图片不会被丢掉后只发文本。</exception>
    /// <remarks>
    /// <para>
    /// 请求形状（OpenAI 兼容端点）：用户消息的 <c>content</c> 是部件数组，先 <c>{"type":"text"}</c>，
    /// 再每张图片一个 <c>{"type":"image_url","image_url":{"url":"data:image/png;base64,…"}}</c>。
    /// Anthropic 的 OpenAI 兼容端点（<c>https://api.anthropic.com/v1</c>）收这一形状。
    /// </para>
    /// <para>
    /// <b>上限归提供商，框架不缩放、不拆分</b>，超出就是一次失败的调用。可移植的做法：
    /// <list type="bullet">
    /// <item>每张图片的<b>原始字节不超过约 3.75 MB</b>（base64 后 5 MB，Amazon Bedrock 上的 Claude 的上限）；
    /// 只用 Claude API 时上限是 base64 后 10 MB（原始约 7.5 MB）。</item>
    /// <item>每边不超过 8000 px；一次超过 20 张时 Claude 对每张收紧尺寸上限（每边不超过 3000 px 在各平台都安全），最稳妥的是一次不超过 20 张。</item>
    /// <item>长边超过模型原生分辨率（Claude 标准档 1568 px，4.7 及以后 2576 px）的图片会被提供商先缩小再看，
    /// 多出的像素只增加传输量与延迟。A4/Letter 页面按 150 DPI 栅格化（约 1275×1650）对正文足够清楚。</item>
    /// <item>整个请求体也有上限（OpenAI 约 50 MB，Claude API 128 MB 且其他平台更低）；页数多时分批调用。</item>
    /// </list>
    /// 图片的 token 由提供商按像素计（Claude 约为 ⌈宽/28⌉×⌈高/28⌉，并有封顶），无法从文本长度估算：
    /// 计量与预算请读返回值里的 <see cref="AiUtilityResponse.InputTokens"/>。
    /// 大图请求更慢，必要时调高提供商的 <c>TimeoutSeconds</c>（自带提供商为 <see cref="Options.AiUtilityInlineProvider.TimeoutSeconds"/>）。
    /// </para>
    /// <para>
    /// 失败日志不含图片内容：请求体从不进日志，写进日志的提供商错误文本先经 <see cref="AiUtilityImage.RedactEncodedData"/> 抹掉数据 URL 与长 base64 串
    /// （以及实现拿得到的 API Key，与 <see cref="ExecuteAsync"/> 同一口径）。
    /// </para>
    /// </remarks>
    Task<AiUtilityResponse?> ExecuteWithImagesAsync(
        string systemPrompt,
        string userMessage,
        IReadOnlyList<AiUtilityImage> images,
        AiUtilityCallOptions? options = null,
        CancellationToken cancellationToken = default)
        => throw new NotSupportedException(
            $"{GetType().Name} does not support image input (IAiUtility.SupportsImageInput is false); the images would otherwise be dropped.");
}
