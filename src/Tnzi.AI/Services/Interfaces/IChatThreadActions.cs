namespace Tnzi.AI.Services;

/// <summary>
/// 回到线程里的一条用户消息之前，不发送：那条消息与它之后的全部消息从线程里去掉，下一轮从它之前接着走。
/// </summary>
/// <remarks>
/// <para>
/// 与编辑 / 重新生成用的是同一个截断：线程里的消息删掉，外部 CLI 的下一轮从保留下来的最后一轮的会话条目处分叉续接
/// （claude：<c>--resume &lt;会话&gt; --resume-session-at &lt;条目&gt; --fork-session</c>），被去掉的轮次不在 agent 的记忆里；
/// 截断不了的 provider 开新会话并在那一轮里说明。只是这里什么都不发：那条消息交还给调用方（放回输入框）。
/// </para>
/// <para>
/// 只在线程空闲时可以：没有一轮在跑、没有等回答的请求、队列里没有消息。这几条在截断时于线程的消息锁内、同一事务里再核一次，
/// 不满足时 409 <c>AI_THREAD_BUSY</c>，什么都不改。
/// </para>
/// <para>
/// 应用可以从自己的端点调它（例如回退之后再把代码工作区还原到那一轮开始时）：结果里的 <c>DroppedRunIds</c> 第一个就是那条消息开始的运行。
/// </para>
/// </remarks>
public interface IChatThreadRewind
{
    /// <summary>
    /// 把 <paramref name="userId"/> 的线程 <paramref name="threadId"/> 回退到 <paramref name="messageId"/> 之前。
    /// 线程不存在或不是他的 404 <c>AI_THREAD_NOT_FOUND</c>；消息不是这条线程里的用户消息 400 <c>AI_MESSAGE_NOT_REWINDABLE</c>；
    /// 线程不空闲 409 <c>AI_THREAD_BUSY</c>。
    /// </summary>
    Task<Result<RewindThreadResultDto>> RewindAsync(Guid userId, Guid threadId, Guid messageId, CancellationToken ct = default);
}

/// <summary>
/// 从一轮已完成对话的回答处分叉出一个新对话：新线程属于同一个用户，沿用源线程的 Agent 与元数据，含那条回答与它之前的全部消息；
/// 源线程不变。
/// </summary>
/// <remarks>
/// <para>
/// 新线程记下 <c>ForkedFromThreadId</c> / <c>ForkedFromMessageId</c>。外部 CLI 的第一轮在源会话里那一轮结束的条目处分叉续接
/// （<c>--resume &lt;源会话&gt; --resume-session-at &lt;条目&gt; --fork-session</c>）；续接被拒（例如新线程的工作目录里找不到源会话）
/// 或 provider 截断不了时，开新会话并在那一轮里交上一段有预算的历史摘录。内建引擎的线程从消息表读历史，复制过来的消息就是历史。
/// </para>
/// <para>
/// 每轮元数据随消息一起复制（应用放在那里的运行选择，例如权限模式，随之沿用）；模型与推理强度是每轮由输入框带的，
/// 由界面把当前的选择带到新线程。
/// </para>
/// </remarks>
public interface IChatThreadFork
{
    /// <summary>
    /// 从 <paramref name="userId"/> 的线程 <paramref name="threadId"/> 的助手消息 <paramref name="throughMessageId"/> 处分叉。
    /// 线程不存在或不是他的 404 <c>AI_THREAD_NOT_FOUND</c>；消息不是结束了一轮已完成对话的助手消息 400 <c>AI_MESSAGE_NOT_FORKABLE</c>。
    /// </summary>
    Task<Result<ForkThreadResultDto>> ForkAsync(Guid userId, Guid threadId, Guid throughMessageId, CancellationToken ct = default);
}

/// <summary>
/// 线程上外部 CLI 运行的会话事实，给核心与应用读。契约在核心、实现在 <c>Tnzi.AI.Cli</c>；
/// 没加载它时回退实现对每个问题都答「没有」。
/// </summary>
public interface ICliThreadSessions
{
    /// <summary>
    /// 回答这些用户消息的运行（每条消息开始的那一轮），按 <paramref name="userMessageIds"/> 的先后，同一条消息有几次运行时按创建先后。
    /// </summary>
    Task<IReadOnlyList<Guid>> GetRunsAnsweringAsync(
        Guid threadId, IReadOnlyList<Guid> userMessageIds, CancellationToken ct = default);

    /// <summary>写下 <paramref name="assistantMessageId"/> 作为它最后一段回答的运行；没有（不是外部 CLI 的一轮）时为 null。</summary>
    Task<CliTurnRun?> FindRunEndingWithAsync(Guid threadId, Guid assistantMessageId, CancellationToken ct = default);

    /// <summary>
    /// 线程最近一次留下来的会话：最近结束的那次运行留下的，它回答的消息仍在线程里、它不是被中断的。
    /// 没有时为 null：从没有过外部运行，最近那次运行被中断了（会话停在半截），或者它被回退丢掉了
    /// （那个会话里有已经不在线程里的轮次，原样续接会把它们带回来）。线程上有一轮在跑时答的是上一轮的。
    /// </summary>
    Task<CliThreadSession?> GetLatestSessionAsync(Guid threadId, CancellationToken ct = default);
}

/// <summary><see cref="ICliThreadSessions"/> 在没加载 <c>Tnzi.AI.Cli</c> 时的回答：没有外部运行。</summary>
public sealed class NoOpCliThreadSessions : ICliThreadSessions
{
    /// <inheritdoc />
    public Task<IReadOnlyList<Guid>> GetRunsAnsweringAsync(
        Guid threadId, IReadOnlyList<Guid> userMessageIds, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<Guid>>([]);

    /// <inheritdoc />
    public Task<CliTurnRun?> FindRunEndingWithAsync(Guid threadId, Guid assistantMessageId, CancellationToken ct = default)
        => Task.FromResult<CliTurnRun?>(null);

    /// <inheritdoc />
    public Task<CliThreadSession?> GetLatestSessionAsync(Guid threadId, CancellationToken ct = default)
        => Task.FromResult<CliThreadSession?>(null);
}
