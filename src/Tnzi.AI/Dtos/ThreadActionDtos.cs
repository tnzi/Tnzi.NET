namespace Tnzi.AI.Dtos;

/// <summary>
/// <c>POST chat/threads/{id}/rewind</c>：回到线程里的这条用户消息之前。
/// </summary>
public class RewindThreadRequestDto
{
    /// <summary>要回退到的用户消息（调用者自己在这条线程里发的）；它与它之后的消息都从线程里去掉。</summary>
    [Required]
    public Guid MessageId { get; set; }
}

/// <summary>
/// 回退的结果：被去掉的那条用户消息（交还给输入框），以及截断丢掉的外部 CLI 运行。
/// </summary>
public class RewindThreadResultDto
{
    /// <summary>线程。</summary>
    public Guid ThreadId { get; set; }

    /// <summary>被去掉的那条用户消息原来的 id（已不在线程里）。</summary>
    public Guid MessageId { get; set; }

    /// <summary>那条消息的文本。</summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>那条消息随带的附件（用户上传的图片、PDF 与文件），内容以 base64 内联：线程里的副本已随消息删掉。</summary>
    public List<RewoundAttachmentDto> Attachments { get; set; } = [];

    /// <summary>那条消息存下的每轮元数据（JSON 对象）；没有时为 null。</summary>
    public JsonElement? Metadata { get; set; }

    /// <summary>
    /// 截断丢掉的外部 CLI 运行，按轮次先后：第一个是这条消息开始的那一轮（它被插话分成几段时也只有一个）。
    /// 内建引擎的线程、以及那几轮没有交给外部 CLI 时为空。
    /// </summary>
    public List<Guid> DroppedRunIds { get; set; } = [];
}

/// <summary>被回退的用户消息随带的一个附件。</summary>
public class RewoundAttachmentDto
{
    /// <summary>文件名；没有时为 null。</summary>
    public string? FileName { get; set; }

    /// <summary>媒体类型。</summary>
    public string MediaType { get; set; } = string.Empty;

    /// <summary>内容（base64）。</summary>
    public string Data { get; set; } = string.Empty;
}

/// <summary>
/// <c>POST chat/threads/{id}/fork</c>：从这条回答处分叉出一个新对话。
/// </summary>
public class ForkThreadRequestDto
{
    /// <summary>结束了一轮已完成对话的助手消息；新对话含它与它之前的全部消息。</summary>
    [Required]
    public Guid ThroughMessageId { get; set; }
}

/// <summary>
/// 分叉的结果。
/// </summary>
public class ForkThreadResultDto
{
    /// <summary>新线程。</summary>
    public Guid ThreadId { get; set; }

    /// <summary>源线程。</summary>
    public Guid SourceThreadId { get; set; }

    /// <summary>新线程从源线程的哪条消息处分出来（请求里的 <c>ThroughMessageId</c>）。</summary>
    public Guid SourceMessageId { get; set; }

    /// <summary>
    /// 写下那条回答的外部 CLI 运行（分叉点那一轮的结束）；那一轮不是外部 CLI 的运行时为 null。
    /// 应用据此找到它为那一轮结束时留下的快照（例如代码工作区）。
    /// </summary>
    public Guid? SourceRunId { get; set; }
}

/// <summary>
/// 一条线程分叉自哪里（线程 DTO 的 <c>ForkedFrom</c>）。源线程被删掉之后仍在，只是 <see cref="ThreadTitle"/> 为 null。
/// </summary>
public class ThreadForkOriginDto
{
    /// <summary>源线程。</summary>
    public Guid ThreadId { get; set; }

    /// <summary>源线程里分叉点那条助手消息。</summary>
    public Guid MessageId { get; set; }

    /// <summary>源线程此刻的标题；它已不存在、或不归这条线程的主人时为 null。只在线程详情里给，列表不查。</summary>
    public string? ThreadTitle { get; set; }
}

/// <summary>
/// 一条线程最近一次留下来的外部 CLI 会话（<see cref="Tnzi.AI.Services.ICliThreadSessions.GetLatestSessionAsync"/>）。
/// </summary>
/// <param name="RunId">留下它的运行。</param>
/// <param name="SessionId">provider 侧的会话 id（claude：<c>claude --resume &lt;id&gt; --fork-session</c> 能接着它）。</param>
/// <param name="WorkDirectory">那次运行的工作目录：编码 CLI 按目录存会话，要在这里续接；不知道时为 null。</param>
/// <param name="ProviderKey">运行所在的 CLI（例如 <c>claude</c>）；不知道时为 null。</param>
public sealed record CliThreadSession(Guid RunId, string SessionId, string? WorkDirectory, string? ProviderKey);

/// <summary>
/// 一轮回答由哪次外部 CLI 运行写下，以及它是否正常完成（<see cref="Tnzi.AI.Services.ICliThreadSessions.FindRunEndingWithAsync"/>）。
/// </summary>
/// <param name="RunId">运行。</param>
/// <param name="Completed">运行以 <c>Completed</c> 结束（不是失败、取消、超时或还在跑）。</param>
public sealed record CliTurnRun(Guid RunId, bool Completed);
